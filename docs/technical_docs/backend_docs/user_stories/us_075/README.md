# US-075 — Parent portal

> As a parent, I want to view my linked student's lessons, learning materials and payments so that I can follow their learning and billing.

[Issue #213](https://github.com/JStec0312/Tutoring-CRM-System/issues/213).

## Scope

Parents can register, confirm their email and sign in to the parent portal. A parent invites a registered, active student by email. The student opens the link, signs in with the invited account, sees the parent's username and explicitly accepts the connection. The parent portal lists connected students and provides their lessons, shared materials and payment statuses for a selected tutoring agreement.

The portal is read-only. Parent-specific routes reuse the existing Student read handlers and response contracts. Shared material list/download endpoints also permit connected parents. Student self-service routes and all lesson, material and billing mutations remain protected. Multiple students can connect with one parent, and a student can connect with multiple parents.

## FILES

- Registration: [RegisterParent](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/RegisterParent/), [RegisterWithGoogle](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Auth/RegisterWithGoogle/)
- Implementation: [InviteStudent](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Parents/InviteStudent/), [GetParentInvitation](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Parents/GetParentInvitation/), [AcceptParentInvitation](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Parents/AcceptParentInvitation/), [GetConnections](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Parents/GetConnections/)
- Pending invitations: [GetPendingStudentInvitations](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Parents/GetPendingStudentInvitations/)
- Read access: [ParentStudentAccess](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Parents/Common/ParentStudentAccess.cs), [AgreementAccessQueries](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Common/Authorization/AgreementAccessQueries.cs)
- Reused reads: [GetStudentAgreements](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Students/GetStudentAgreements/), [GetStudentLessons](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Students/GetStudentLessons/), [GetStudentCharges](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Students/GetStudentCharges/), [GetLearningMaterials](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LearningMaterials/GetLearningMaterials/), [DownloadLearningMaterial](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LearningMaterials/DownloadLearningMaterial/)
- Domain: [ParentInvitation](../../../../../TutoringManagementSystem/Tutoring.Domain/Parents/ParentInvitation.cs), [ParentStudentLink](../../../../../TutoringManagementSystem/Tutoring.Domain/Parents/ParentStudentLink.cs)
- Messaging contract: [ParentInvitationCreatedIntegrationEvent](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Messaging/Contracts/ParentInvitationCreatedIntegrationEvent.cs)
- Email handler: [ParentInvitationCreatedEmailHandler](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Mailing/Handlers/ParentInvitationCreatedEmailHandler.cs)
- Email template: [ParentInvitationEmailTemplate](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Mailing/Templates/ParentInvitationEmailTemplate.cs)
- Persistence: [ParentInvitationConfiguration](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Persistence/Configurations/ParentInvitationConfiguration.cs), [ParentStudentLinkConfiguration](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Persistence/Configurations/ParentStudentLinkConfiguration.cs)
- Migration: [AddParentStudentConnections](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/Persistence/Migrations/20261223212103_AddParentStudentConnections.cs)
- Read tests: [ParentStudentReadTests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Parents/ParentStudentReadTests.cs)
- Tests: [ParentConnectionTests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Parents/ParentConnectionTests.cs), [RegisterParentTests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/RegisterParent/RegisterParentTests.cs), [RegisterWithGoogleTests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/Auth/RegisterWithGoogle/RegisterWithGoogleTests.cs)
- Bootstrap: [bootstrap.sql](../../../../../bootstrap/bootstrap.sql), [development data](../../bootstrap.md)

Controllers, handlers, commands/queries, request contracts and response contracts each have their own files within the use-case slices.

## API

| Method | Endpoint | Auth | Result |
| --- | --- | --- | --- |
| POST | `/api/auth/register/parent` | Anonymous | Creates a pending Parent account; returns `201 Created` with `{ userId }`. Body: `{ email, userName, password }`. |
| GET | `/api/auth/email/confirm?token=...` | Anonymous | Existing email confirmation activates the account. |
| POST | `/api/auth/google/register` | Anonymous continuation | Existing Google registration also accepts `role: "Parent"`. |
| POST | `/api/auth/login` or `/api/auth/mobile/login` | Anonymous | Existing web/native session flow accepts active Parent accounts. |
| POST | `/api/parents/me/student-invitations` | `Parent` role | Body: `{ email }`. Creates an invitation and outbox message; returns `200 OK` with `{ invitationId, invitationUrl, validUntilUtc }`. |
| GET | `/api/parents/me/student-invitations` | `Parent` role | Returns only the caller's current pending invitations as `{ invitationId, email, validUntilUtc }[]`, newest first, with `Cache-Control: no-store`. |
| GET | `/api/parent-invitations/{token}` | `Student` role, invited email | Returns `200 OK` with `{ parentName, validUntilUtc }`, without creating a connection. Response uses `Cache-Control: no-store`. |
| POST | `/api/parent-invitations/{token}/accept` | `Student` role, invited email | Creates the connection; returns `200 OK` with `{ studentId }`. No request body. |
| GET | `/api/parents/me/students` | `Parent` role | Returns `200 OK` with `{ studentId, displayName }[]` for the caller's connected, active students, sorted by display name. No matches returns `[]`. |
| GET | `/api/parents/me/students/{studentId}/agreements` | `Parent` role, active connection | Reuses the Student agreement query and `StudentAgreementResponse[]`. |
| GET | `/api/parents/me/students/{studentId}/agreements/{agreementId}/lessons` | `Parent` role, active connection | Reuses `StudentLessonResponse[]`: dates, planned topic, status and cancellation reason. |
| GET | `/api/parents/me/students/{studentId}/agreements/{agreementId}/charges` | `Parent` role, active connection | Reuses `StudentChargeResponse[]`: amounts, currencies and optional payment dates. |
| GET | `/api/learning-materials?tutoringAgreementId=...` | Participant or linked `Parent` | Existing metadata response, scoped to the accessible agreement. |
| GET | `/api/learning-materials/{materialId}/download` | Participant or linked `Parent` | Existing attachment download with `Cache-Control: no-store`; authorization is checked on every request. |

### Errors and permissions

Authentication is required for connection endpoints (`401`); the wrong role receives `403`. Parent and student account identifiers come from the JWT `sub` claim, never a request-supplied account identifier.

- An unknown or inactive student recipient returns `404 Students.NotFound`, without creating an invitation or email event.
- An existing Parent+Student connection returns `409 Parents.AlreadyLinked`.
- An unknown token returns `404 ParentInvitations.NotFound`.
- An expired, replaced or used invitation, or a deleted/inactive parent, returns `409 ParentInvitations.Unavailable`.
- A student whose account email differs from the recipient receives `403 ParentInvitations.RecipientMismatch`, including on the preview endpoint.
- Existing registration uniqueness, password-policy and email-confirmation checks apply. Pending accounts cannot log in.

## Implementation

### Parent accounts

`UserRole.Parent` uses the existing string role mapping. Password registration atomically saves a pending `UserAccount`, verification token and registration outbox message. No Tutor or Student profile is created. Google registration reuses the verified-email continuation flow. Login, refresh and sign-out reuse the existing web cookie and native refresh-token endpoints; issued JWTs carry the Parent role. See [US-001](../us_001/README.md), [US-002](../us_002/README.md) and [US-073](../us_073/README.md).

### Invitations and connections

The feature reuses `IStudentInvitationTokenGenerator`, `StudentInvitationOptions`, `InvitationStatus`, the outbox/RabbitMQ email pipeline and the client's existing invitation screen and return-after-login mechanism from [US-006](../us_006/README.md). `ParentInvitation` is separate because a parent connection does not create a `TutoringAgreement` or carry agreement fields.

The parent invitation handler resolves the recipient to an active registered Student account and rejects existing connections. Resending expires earlier `Created` or `Sent` invitations for the same Parent+Recipient pair. These records remain stored; another parent's invitations are unaffected. Invitation expiration, the new invitation and `parent-invitations.created.v1` outbox event are saved together.

The invitation table stores the token hash. The raw token appears in the returned link and the serialized outbox payload needed for email delivery; it is not logged. Validity uses the configured invitation lifetime and UTC `TimeProvider`.

`ParentInvitationCreatedEmailHandler` reconstructs `/parent-invitations/{token}`, HTML-encodes the parent's username and link, and sends the email through `IMailer`. The dispatcher skips unavailable invitations and inactive parent accounts. The HTTP response confirms persistence and queued delivery; it does not wait for SMTP. The invitation remains `Created` until accepted or expired; the email worker does not mark it `Sent`.

The invited student can preview the parent's username and expiry before confirming. Acceptance validates the token, status, expiry, parent account and recipient email, then resolves the Student from the signed-in account. A conditional status update claims the invitation in the same transaction that inserts `ParentStudentLink`. Concurrent use of the same invitation produces one success and one conflict. The composite Parent+Student key also prevents duplicate connections across invitations. It creates no agreement, lesson, billing account or payment.

The link and invitation tables are added by `AddParentStudentConnections`; existing tables are unchanged. The migration was verified against isolated integration-test databases and then applied to the local development TutoringDb after an explicitly authorized reset. All 35 migrations are recorded, including AddParentStudentConnections.

Deleting either connected account removes its connections, invitations and related queued emails using the existing account-deletion flow. A parent listing omits archived students and inactive student accounts.

### Read-only student data

The three Parent agreement routes are additional actions in the existing Student read controllers. Commands/queries, handlers and response contracts remain in separate files. The original `/api/students/me/...` actions still require the Student role; a Parent cannot use them to impersonate a student.

Each Parent read resolves the active Parent+Student connection using the authenticated parent ID and route student ID. It requires an active parent account, active Student profile and active student account. Missing, foreign or inactive links return `404 Students.NotFound`. Lesson and charge queries additionally verify that the requested agreement belongs to that student; foreign and missing agreements return `404 Students.AgreementNotFound`.

Material list/download use the dedicated read-only `ForReader` query, which permits existing participants or an active parent connection to the agreement's student. Write handlers retain `ForParticipant`/`ForTutor`; the new access rule is not applied to mutations. Material reads return the same Draft/Published materials as the Student portal. Archived/deleted materials remain inaccessible, as do materials from another student's agreements. Missing and unauthorized material contexts return the existing `404 LearningMaterials.ContextNotFound`.

No tutor private notes, lesson notes, storage locations or account credentials are added to response contracts. The billing view shows active lesson charges, actual paid dates and unpaid balances per currency, matching the Student settlements screen. It does not create payments or change payment allocation. The read views require no additional migration beyond the connection tables described above.

### Client and bootstrap

The parent has one dashboard at `/parent`. A student picker selects from the connected students, defaulting to the first available student. The selected student's tutoring agreements and Lessons, Materials and Payments sections render inline in the same dashboard. The implementation reuses `AgreementPicker`, the responsive `StudentTable`, `StudentPage`, query feedback, `MaterialDownloadButton`, amount/date formatting and the existing Student API adapters. Changing student remounts only the student details and cancels its requests; changing agreement unmounts the previous section. Session changes remount the whole dashboard. Loading, empty, retry and download-error states remain supported. Old `/parent/students/{studentId}` links redirect to `/parent?studentId=...` and preselect an accessible student; they no longer render another page.

The parent dashboard reuses shared form controls, the authenticated API client and workspace loading/error/retry handling. It opens the invitation email form through an Invite student action, confirms creation, and refreshes the connected-student and outgoing pending-invitation lists after submission. A parent without students or pending invitations sees an empty dashboard with actions instead of a no-students notice. Sign-out stays in the shared dashboard header while viewing any student. Parent state is remounted for each session.

`/parent-invitations/{token}` reuses the existing invitation screen with Parent-specific text, preview and acceptance endpoint. The token and invitation kind survive web reloads in the tab and are retained during sign-in. Both web and native layouts retain the existing role guards. Student and Tutor mutation permissions remain unchanged. The entire Parent route group is guarded for Parent accounts on web and native.

The development bootstrap adds active account `parent.dev@test.pl` with password `Password123!` and deterministic ID ending in `004`. It starts without connected students so the invitation flow can be exercised. Repeating the bootstrap adds this account to existing sample data without duplicating lessons or billing records. The script was run successfully against the recreated local development database. It produced 4 accounts (including one active Parent), 3 Student profiles, 4 agreements, 10 lessons and 4 charges. Parent invitation and connection tables start empty.

## Diagrams

![Parent invitation and connection flow](diagrams/parent_invitation_flow.svg)

[PlantUML source](diagrams/parent_invitation_flow.puml)

![Parent student read access](diagrams/parent_student_read.svg)

[Read access PlantUML source](diagrams/parent_student_read.puml)

## Tests

`ParentConnectionTests` covers invitation/outbox persistence, token hashing, recipient preview, explicit acceptance, parent isolation, replay rejection, duplicate connections, replaced invitations, independent invitations from different parents, concurrent acceptance, invalid/expired links, recipient mismatch, deleted parents, role checks, missing students, account-deletion cleanup and repeatable bootstrap with a working Parent login.

`RegisterParentTests` covers email confirmation, inactive-account rejection, invalid credentials, web/native login and refresh, Parent claims and blocked lesson access. `RegisterWithGoogleTests` covers Parent registration for both session types. Existing `AcceptStudentInvitationTests` provide regression coverage for tutor invitations.

`ParentInvitationEmailTests` verifies the parent-specific link, recipient, expiry and HTML escaping through a recording mailer. Its single case passed.

`ParentStudentReadTests` covers linked reads, paid/unpaid amounts in different currencies, file downloads, private-field exclusion, foreign/missing students and agreements, connection removal, archived/deleted students, unavailable materials, role checks and rejection of lesson/material/billing mutations. The administrator material-download regression fixture uses an active persisted account to test role denial rather than authentication failure.

Client tests cover sending a parent invitation, validation, success and conflict feedback, loading connected students, refresh, preserved return links, parent preview, explicit acceptance, wrong-recipient errors and retry. Existing student-invitation and portal-selection tests are retained. The parent read tests exercise all three sections, file downloads, agreement/student switching, stale request cancellation, empty states and retry; existing Student API and flow tests verify that their default endpoints are preserved.

Validation: 32 selected API integration cases passed on SQL Server using Testcontainers, and 28 selected client cases passed. Integration tests verify outbox persistence with messaging hosted services disabled; full RabbitMQ/SMTP delivery has not been exercised. TypeScript and lint checks passed. The PlantUML source was rendered to SVG and the diagram was visually inspected. The parent dashboard, on-demand invitation form and shared dashboard sign-out were manually verified in Expo web. No native device verification has been performed. The read-view client selection added 27 passing cases; the focused API rerun passed all 11 cases after correcting two test fixtures; the other 17 selected Student/material regression cases had passed in the preceding run.

Run from `TutoringManagementSystem` with Docker access:

```powershell
dotnet test Tutoring.IntegrationTests/Tutoring.IntegrationTests.csproj --no-restore -m:1 -p:OutputPath=bin/ParentLinkTests/ --filter 'FullyQualifiedName~ParentConnectionTests|FullyQualifiedName~RegisterParentTests|FullyQualifiedName~AcceptStudentInvitationTests'
```

Read-view checks (from the respective repository):

```powershell
dotnet test Tutoring.IntegrationTests/Tutoring.IntegrationTests.csproj --no-restore -m:1 -p:OutputPath=bin/ParentReadTests/ --filter 'FullyQualifiedName~ParentStudentReadTests|FullyQualifiedName~StudentWorkspaceTests|FullyQualifiedName~DownloadLearningMaterialTests'
npx vitest run tests/features/parent tests/features/student/student-api.test.ts tests/features/student/student-flows.test.tsx
```

## Student invitation inbox follow-up (#201)

The student overview and Notifications now list pending invitations from parents and tutors. `GET /api/students/me/invitations` is recipient-scoped and excludes credentials. `POST /api/students/me/invitations/{invitationId}/accept` accepts `{ type: "Parent" }` for a parent invitation and reuses `AcceptParentInvitationHandler`, including recipient, expiry, status and atomic one-use checks. Parent email links remain supported.

The inbox follow-up is tracked by [#201](https://github.com/JStec0312/Tutoring-CRM-System/issues/201) and documented with its API, implementation, tests and diagram in [US-006](../us_006/README.md#received-invitation-inbox-201). It introduces no additional migration.

## Parent dashboard follow-up (#213)

`GET /api/parents/me/student-invitations` reads the parent account ID from JWT `sub` and returns only its unexpired Created/Sent invitations that do not already have a connection. Replaced, accepted and expired invitations are excluded. Results contain the invitation ID, recipient email and expiry, with no token, hash or raw invitation URL. Empty results are `200 OK` with `[]`; missing authentication is `401` and other roles receive `403`.

The dashboard loads connected students and pending invitations together. It shows each section only when it has entries and opens the email form through Invite student. Success closes the form and reloads both lists. A conflict keeps the form and entered email available. The shared dashboard header exposes the English Sign out action for every selected student. There is no separate student-read page or back-to-portal action.

The ParentConnectionTests pending-list case verifies ownership, replacement, acceptance, expiry, exclusion of credentials and authorization. Client coverage verifies the quiet empty dashboard, on-demand form, refreshed pending list, conflicts and sign-out from the shared dashboard. No migration is needed for this follow-up.

Follow-up validation: all 16 ParentConnectionTests cases passed, including the pending-invitation ownership and availability checks. Client tests cover the quiet empty dashboard, invitation submission/refetch, existing pending invitations and sign-out from the unified dashboard. The local API was fully restarted after adding the handler so MediatR registration was refreshed.

The combined auth, parent and invitation client selection passed all 135 cases. TypeScript and lint checks passed.

## Unified dashboard follow-up (#213)

Connected-student selection is part of the Parent dashboard. The default selected student is the first accessible entry, and an empty student list keeps the dashboard content empty. Invite student, refresh, pending invitations and Sign out remain on the same screen. Selecting another student resets agreement/section state and aborts obsolete reads without navigation. A previously selected student that disappears on refresh falls back to the first remaining student.

The client tests cover inline student selection, removal of separate view/back links, default selection, clearing the previous student's data, shared sign-out, existing read sections, empty states and invitations. Backend contracts, authorization and schema are unchanged.

Unified-dashboard validation: all 25 selected parent and portal-routing tests passed. TypeScript and lint passed. Expo web verification covered parent sign-in, the inline student picker and switching to materials on the same dashboard. The updated PlantUML was rendered to SVG and visually inspected.
