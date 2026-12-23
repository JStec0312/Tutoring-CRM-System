# Account deletion — issue #158

`DELETE /api/users/me` requires an authenticated active account and the JSON body
`{"confirmDeletion":true}`. The account ID comes exclusively from the access token.
Success returns `200 OK` with `{"status":"Deleted"}` and clears the refresh cookie.
Missing authentication or a previously deleted account returns `401`.
Missing/false confirmation returns `400 Users.AccountDeletionNotConfirmed`.

The handler uses one serializable transaction to replace the account email with a
unique address under `deleted.invalid`, replace the user name and linked student
display name with `Deleted user`, clear the password, and mark the account deleted.
The linked student is archived and the tutor becomes inactive. Account and participant
IDs remain to preserve lesson and billing references. Existing access tokens are
rejected on subsequent authenticated HTTP requests by checking account status.
Refresh, password-reset, email-verification and Google continuation tokens and Google
account links are removed.

All participant agreements are ended. Private notes owned by a deleted tutor are
cleared; the other tutor's private notes are preserved. Future scheduled lessons
are cancelled with reason `Account deleted`. Past lessons, charges and payments
remain available to the other participant with the anonymized participant name.
Ended agreements cannot be reactivated or used to schedule new lessons.
There is currently no lesson reminder worker in this backend.

Invitations sent by the deleted tutor or addressed to the deleted email are removed,
along with associated auth/invitation outbox payloads, including processed payloads.
The email dispatcher also checks whether the account/invitation still exists before
sending messages already published to RabbitMQ.

All files uploaded by the deleted account are marked deleted and queued for the
existing `LearningMaterialCleanup` outbox worker. They become inaccessible immediately;
physical removal is asynchronous and retries on failure. Files uploaded by the
other participant remain. A running outbox worker and file-storage access are required
for physical cleanup. No schema migration is required.

This is structured profile anonymization, not guaranteed anonymization of arbitrary
shared content. Lesson notes, whiteboards, agreement titles, payment references and
the other participant's files can contain identifying text and are preserved as
part of their history. The endpoint does not modify backup copies; their retention
is managed separately. Restoring an older backup requires reapplying subsequent deletion requests.
Already delivered emails cannot be recalled.

## Active connection cleanup

After the transaction commits, the API aborts all SignalR whiteboard connections
registered for the deleted account. Other participants stay connected. Registering
connections before rechecking the account status closes the race between account
deletion and a whiteboard handshake. A deleted account cannot reconnect with its
old CRM token. The registry is local to the current single API instance; scaling
to multiple API instances requires distributing account-disconnect commands.

The API also calls LiveKit `RemoveParticipant` for this account identity in every
active `lesson-` room, including calls left connected after a lesson ended. Other
identities and rooms are preserved. A durable `AccountVideoDisconnect` outbox
message is saved in the deletion transaction. The API makes an immediate attempt
with a five-second timeout; the outbox worker repeats the operation and retries
service failures. Removing an already absent participant/room is harmless. A
LiveKit outage does not roll back account deletion, so video disconnection can be
delayed until the service recovers. No new CRM video credentials can be issued
for the deleted account.

Self-hosted LiveKit does not revoke already issued video JWTs when a participant
is removed. This operation disconnects active calls; a previously copied video
token can still be reused directly until it expires. This is separate from the
CRM tokens, which are immediately blocked. See the [LiveKit token documentation](https://docs.livekit.io/frontends/reference/tokens-grants/).

The frontend exposes deletion in both profile screens. It requires opening the
confirmation section and holding the destructive button continuously for three
seconds. Releasing, blurring, hiding the page/app, navigating away or changing
account cancels the hold. A typed `DELETE` confirmation is also available for
keyboard and assistive-technology users. Success clears the local session and
synchronizes logout across browser tabs; failure keeps the session and allows retry.

Verification: `DeleteAccountTests` covers both participant roles, preserved lesson
and billing history, future cancellation, file cleanup queuing, token removal,
authorization and explicit confirmation. `UserAccountTest` covers credential removal,
stable unique anonymized addresses and preventing reactivation.
