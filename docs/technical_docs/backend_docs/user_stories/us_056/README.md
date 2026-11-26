# US-056 - Join a lesson video call

> As a student and tutor, we want audio and video calls in the app so that remote lessons do not require external tools.

## Scope

The backend issues a LiveKit access token and connection details to the authenticated tutor or student assigned to a lesson. The lesson must have status `InProgress`. The client uses the returned credentials to connect to LiveKit; this endpoint does not establish the audio/video connection itself.

This document describes the current working-tree implementation. Token issuance is implemented, but the local integration tests still contain expectations from an earlier join policy; see [Tests](#tests).

## FILES

- Feature: [JoinVideoCall](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/JoinVideoCall/)
- Participant filtering: [AgreementAccessQueries.cs](../../../../../TutoringManagementSystem/Tutoring.Api/Features/Common/Authorization/AgreementAccessQueries.cs)
- Token generation and options: [LiveKit infrastructure](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/LiveKit/)
- Integration tests: [JoinVideoCallTests.cs](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/LiveLessons/JoinVideoCall/JoinVideoCallTests.cs)
- Error mapping: [GlobalExceptionHandler.cs](../../../../../TutoringManagementSystem/Tutoring.Api/GlobalExceptionHandler.cs)

## API

| Method | Endpoint | Auth | Result |
| --- | --- | --- | --- |
| POST | `/api/lessons/{lessonId}/video-call/join` | JWT, `Tutor` or `Student` role, and participation in the lesson | Returns connection details and a room-scoped token with `200 OK`. |

The request has no body. `lessonId` is bound from the route, which requires a GUID. The acting account is read from the CRM JWT `sub` claim; the client does not supply an account ID.

### Response

Example response for lesson `4b8c5b52-1d4e-4e80-9f3a-2c1b1a7d6e90`, with the configured five-minute lifetime and an issuance time of `2026-11-23T16:00:00Z`:

```json
{
  "serverUrl": "http://localhost:7880",
  "roomName": "lesson-4b8c5b521d4e4e809f3a2c1b1a7d6e90",
  "accessToken": "<signed LiveKit JWT>",
  "expiresAtUtc": "2026-11-23T16:05:00+00:00"
}
```

| Field | Type | Description |
| --- | --- | --- |
| `serverUrl` | `string` | `LiveKit:PublicUrl`, which must be reachable by the client. |
| `roomName` | `string` | `lesson-` followed by the lesson GUID in `N` format: 32 hexadecimal characters without hyphens. Both lesson participants receive the same room name. |
| `accessToken` | `string` | LiveKit JWT signed with the configured API credentials, carrying the acting account identity and room permissions. |
| `expiresAtUtc` | `DateTimeOffset` | Current UTC time from `TimeProvider` plus `LiveKit:TokenLifetimeMinutes`. |

## Implementation

1. `JoinVideoCallController` requires the `Tutor` or `Student` role and rejects a missing, malformed, or empty GUID in `sub` with `401 Unauthorized`.
2. The controller collects the IP address, user agent, and trace identifier in `RequestMetadata`, then sends `JoinVideoCallCommand` through MediatR with the request cancellation token.
3. `JoinVideoCallHandler` queries `TutoringDbContext.Lessons` with `AsNoTracking()`, `ForParticipant(UserAccountId)`, and the requested lesson ID. Participation means the account belongs to the tutor or student on the lesson's agreement. Role authorization alone is insufficient.
4. A missing or inaccessible lesson raises `LessonNotFoundForUserException`. Both cases return the same `404` code, avoiding disclosure of another participant's lesson.
5. Any status other than `LessonStatus.InProgress` raises `LessonVideoCallUnavailableException`. This includes `Scheduled`, `Completed`, `Cancelled`, and `Missed`. Although the query selects the scheduled start and end, the current handler does not use them to enforce a join window. It does not check the agreement status separately.
6. The handler builds the deterministic room name and token expiry. `LiveKitTokenGenerator` uses `Livekit.Server.Sdk.Dotnet` (currently version `1.2.7`) to sign the JWT with `LiveKit:ApiKey` and `LiveKit:ApiSecret`. The participant identity is `UserAccountId.Value.ToString()`.
7. The controller returns `JoinVideoCallResponse` with `200 OK`. Token issuance does not update the lesson, call `SaveChangesAsync`, or contact the LiveKit server. The handler logs the relevant IDs, expiry, and request metadata without logging the access token.

The generator explicitly sets these video grants:

| Grant | Value | Purpose |
| --- | --- | --- |
| `roomJoin` | `true` | Join the named room. |
| `room` | Generated lesson room name | Scope the join permission to this lesson. |
| `canPublish` | `true` | Publish media tracks. |
| `canSubscribe` | `true` | Subscribe to media tracks. |
| `canPublishData` | `true` | Publish data to the room. |

These permissions are the same for both participants. The generator does not set room administration grants. See [LiveKit access tokens and grants](https://docs.livekit.io/frontends/reference/tokens-grants/) for the grant definitions.

## Errors

| Scenario | HTTP status | Problem Details code |
| --- | --- | --- |
| Missing or invalid CRM authentication | `401 Unauthorized` | Authentication response; no feature-specific code. |
| Authenticated account has neither `Tutor` nor `Student` role | `403 Forbidden` | Authorization response; no feature-specific code. |
| Missing, malformed, or empty GUID in JWT `sub` | `401 Unauthorized` | Returned directly by the controller; no exception code. |
| Lesson does not exist or the caller is not its tutor/student | `404 Not Found` | `Lessons.NotFoundForUser` |
| Owned lesson is not `InProgress` | `409 Conflict` | `Lessons.VideoCallUnavailable` |

`GlobalExceptionHandler` maps the feature's not-found and conflict exceptions to Problem Details and includes their stable `code` values. A non-GUID route segment does not match the controller's `{lessonId:guid}` route.

The feature has no dedicated LiveKit configuration exception or startup validation for these options. An `ArgumentException` from token generation is mapped by the global handler to `400 Request.Invalid`, with the exception message in `detail`. Missing credentials must be corrected in the API configuration; they are not request-body fields.

## Configuration

[LiveKitOptions.cs](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/LiveKit/LiveKitOptions.cs) is bound from the `LiveKit` configuration section by [DependencyInjection.cs](../../../../../TutoringManagementSystem/Tutoring.Infrastructure/DependencyInjection.cs).

| Setting | Default | Purpose |
| --- | --- | --- |
| `LiveKit:ApiKey` | Empty string | API key used to issue tokens. Must match the target LiveKit server. |
| `LiveKit:ApiSecret` | Empty string | Secret used to sign tokens. Must match the target LiveKit server. |
| `LiveKit:PublicUrl` | `http://localhost:7880` | Server URL returned to the client. |
| `LiveKit:TokenLifetimeMinutes` | `5` | Minutes added to the current UTC time when issuing a token. |

The checked-in [appsettings.json](../../../../../TutoringManagementSystem/Tutoring.Api/appsettings.json) also leaves the credentials empty. Supply API configuration through the existing configuration providers, for example environment variables `LiveKit__ApiKey`, `LiveKit__ApiSecret`, `LiveKit__PublicUrl`, and `LiveKit__TokenLifetimeMinutes`. Keep actual secrets outside documentation and source control.

[docker-compose.yml](../../../../../docker-compose.yml) includes a `livekit` service and supplies its `LIVEKIT_KEYS` from `LIVEKIT_API_KEY` and `LIVEKIT_API_SECRET`. The API service's environment block currently does not forward corresponding `LiveKit__...` settings. Configuring the server container alone therefore does not configure the backend token generator. `localhost` in the returned URL refers to the client device, so configure a client-reachable address for other devices.

## Diagram

![Join a lesson video call](diagrams/join_video_call_sequence.svg)

[PlantUML source](diagrams/join_video_call_sequence.puml)

## Tests

The local `Tutoring.IntegrationTests.Features.LiveLessons.JoinVideoCall.JoinVideoCallTests` suite uses the real HTTP pipeline, the shared SQL Server integration fixture, a fixed `TimeProvider`, and explicit test LiveKit credentials. Token assertions validate the signature, issuer, participant identity, room, expiry, and publish/subscribe/data grants. No LiveKit server is contacted by these tests.

The suite contains scenarios for:

- Tutor/student token issuance and a shared room name.
- Join-window boundaries.
- Conflict responses for `Cancelled`, `Completed`, and `Missed` lessons, with unchanged persisted status.
- `404 Lessons.NotFoundForUser` for unknown lessons and unrelated participants.
- Anonymous requests returning `401` and an administrator-only account returning `403`.

### Current test mismatch

`ParticipantsReceiveRoomScopedSignedTokens_ForScheduledAndInProgressLesson` first expects `200` for a newly scheduled lesson. The current handler returns `409` at that step, before the test starts the lesson and requests the student's token. `JoinWindow_IncludesBothBoundaries` also creates scheduled lessons and expects success at selected time boundaries; those success expectations conflict with the current status-only check.

These tests document an older policy and must be reconciled with the intended rule before treating the suite as validation of the current implementation. This documentation change does not alter the handler or tests. No test run or live audio/video verification was performed for this documentation update.

## Participant names and local media connectivity

Join tokens use the account GUID as the stable participant identity (`sub`) and the authenticated account profile username as the display name (`name`). The name is read from the database after lesson access and status validation; it is not supplied by the client. The integration scenario `InProgressLessonToken_UsesAccountIdAndProfileUserName` verifies both participants.

The web call relies on browser camera and microphone permission prompts, without an additional application consent form. Microphone and camera start off; enabling either device requests access through the call controls. Browsers may reuse an existing permission decision. Media device errors are shown separately from connection errors.

Docker Compose advertises `LIVEKIT_NODE_IP` as the RTC address (default `127.0.0.1`). For a physical device, set it to the reachable Windows host LAN IP and set `LIVEKIT_PUBLIC_URL` to the matching signaling address. The Docker bridge address and host loopback are not reachable from a tablet. Browser media capture on a LAN address requires HTTPS. This is a local development setting, not a production network configuration.

## Shared tutor and student live lesson screen

Both roles render `mobile/src/shared/lessons/components/live-lesson-room.tsx`, including the same video call, section controls and participant details. Whiteboard and materials remain explicit placeholders. The video component stays mounted when a different section is selected, so switching sections does not end the call.

`useCurrentLesson` shares React Query state with the active-lesson navigation indicator. Its key includes the session generation and role filter, and it polls every ten seconds. Local lesson status changes invalidate the current-lesson queries immediately. The student sees a waiting state until the tutor starts a lesson; completing a lesson removes its lesson view on the next successful refresh. Provider-owned web/native calls currently survive that removal; explicit call cleanup on lesson completion is not yet connected. Only the tutor has start/end actions. Camera and microphone permissions remain browser-managed.

## Native mobile call implementation

`video-call-provider.native.tsx` owns the native LiveKit Room and audio session above authenticated navigation. `video-call-room.native.tsx` only renders video and device controls using that shared room. Navigating to Calendar preserves the connection and enabled device tracks; a persistent bar provides Return to call and Leave call for tutor and student. The app entry initializes WebRTC through `rtc-setup/setup.native.ts`; the web entry uses the empty default setup module. Both native camera and microphone start disabled. Device controls request Android runtime permissions individually; iOS uses the WebRTC system prompts. Permission errors offer a link to app settings. The room shows participant usernames, local and remote video, connection state, microphone/camera toggles, front/back camera switching and leave. Screen sharing and guaranteed background calling are not implemented. Audio output uses LiveKit's default device routing.

The native provider starts audio before connecting and serializes start, disconnect, and stop operations. Audio stops on explicit leave, fatal disconnection, or provider unmount (including logout), rather than lesson-view unmount. Canceled or delayed connection attempts cannot overwrite a newer session. Selecting another lesson section preserves the mounted view. See [mobile call lifecycle](../../../../mobile/live_lesson/video-calls.md) for implementation details and PlantUML diagrams. A new native development build is required after applying the LiveKit/WebRTC config plugins. Existing Android sources require a non-clean prebuild or equivalent native configuration synchronization before building; installing JavaScript packages alone is insufficient. The physical device must reach both the API and the LiveKit signaling/RTC addresses; loopback development addresses refer to the device itself. Real device media and audio routing remain device validation steps.

## Call presence before joining

`GET /api/lessons/{lessonId}/video-call/presence` returns `{ "isSomeoneWaiting": true | false }`. It requires the authenticated tutor/student assigned to an in-progress lesson; unknown and inaccessible lessons return `404 Lessons.NotFoundForUser`, other lesson statuses return `409 Lessons.VideoCallUnavailable`. The endpoint checks whether the assigned counterpart has an ACTIVE LiveKit participant in this lesson room, excluding the caller (including their other devices) and unrelated identities. A missing room means nobody is waiting. LiveKit failures return `503 Lessons.VideoCallPresenceUnavailable`, not a false empty-room result. Responses are not cacheable.

The shared pre-call screen polls presence every five seconds with React Query while mounted. Polling stops when the call view opens and restarts after leaving. Successful state changes use a polite live announcement; a failed refresh displays unknown availability instead of stale presence. This is polling, not a push notification or websocket subscription. Abrupt disconnects become visible after LiveKit removes the participant and the next successful poll.

`LiveKit:InternalUrl` optionally configures the HTTP RoomService address independently from the public client URL. Docker Compose uses `http://livekit:7880`; otherwise the reader falls back to `PublicUrl`, converting ws/wss to http/https. The server-side request has a four-second timeout. API credentials never go to the presence client.
