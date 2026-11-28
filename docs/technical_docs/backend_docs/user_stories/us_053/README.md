# US-053 — Lesson whiteboard

> As a student and tutor, we want to use a shared whiteboard so that we can write and draw during a lesson.

## Status

The backend read and save endpoints are implemented. Participants can load a scene and save a new version while the lesson is in progress. Real-time collaboration remains part of [US-054](../us_054/README.md).

## Read contract

`GET /api/lessons/{lessonId:guid}/whiteboard`

Requires a bearer token with the `Tutor` or `Student` role. The authenticated account must be the lesson's tutor or its assigned student's linked account. Administrators without either participant role cannot call the endpoint. Missing and inaccessible lessons both return `404` with `Lessons.NotFoundForUser`.

Example response (`200 OK`):

```json
{
  "lessonId": "6fa85f64-5717-4562-b3fc-2c963f66afa6",
  "sceneJson": "{\"elements\":[],\"files\":{}}",
  "version": 0,
  "canEdit": true,
  "updatedAtUtc": null
}
```

- `sceneJson`: serialized Excalidraw scene containing `elements` and `files`. Clients parse this string before passing the scene to the editor. Editor camera, selection, and other local UI state are not part of this contract.
- `version`: persisted scene version; `0` when no record exists.
- `canEdit`: `true` only when the lesson is `InProgress`. The planned lesson end time does not end an in-progress lesson automatically. This flag describes the read state; the save endpoint independently enforces the current lesson status.
- `updatedAtUtc`: last persisted scene timestamp, or `null` when no record exists.

The response uses `Cache-Control: no-store` so browsers and shared HTTP caches do not retain participant scenes. This does not prevent the application's authenticated TanStack Query cache from managing the response.

## Save contract

`PUT /api/lessons/{lessonId:guid}/whiteboard`

Uses the same authentication and participant ownership rules as GET.

Request:

```json
{
  "sceneJson": "{\"elements\":[],\"files\":{}}",
  "expectedVersion": 0
}
```

Response (`200 OK`):

```json
{
  "lessonId": "6fa85f64-5717-4562-b3fc-2c963f66afa6",
  "version": 1,
  "updatedAtUtc": "2026-11-27T12:00:00+00:00"
}
```

- Both request fields are required. `expectedVersion` must be a nonnegative integer equal to the current persisted version. Use `0` when GET returned no saved record.
- The first save creates a record with version `1`. Every successful later save increments the version, including saves of an unchanged scene. A retried request with an old version returns `409`; clients should GET the latest state rather than assume a failed HTTP response means nothing was saved.
- `updatedAtUtc` comes from the server's `TimeProvider`; client timestamps are not accepted.
- Scenes must be JSON objects with exactly an `elements` array and a `files` object (no shared editor UI state), up to `LessonWhiteboard.MaxSceneLength` (2,000,000 UTF-16 characters). The HTTP body limit is 16 MiB to accommodate escaped scene JSON.
- Each element must be an object with a unique nonblank string ID, a nonblank string type, and a positive integer version. If present, `isDeleted` must be boolean. Nondeleted image elements must reference a file present in `files`; deletion tombstones are preserved.
- Each file must have an ID matching its dictionary key, an `image/` MIME type, and a nonempty base64 data URL matching that MIME type. This validates the transport structure and base64 encoding, not the complete image format or every Excalidraw element attribute.
- Only `InProgress` lessons accept writes, even when the planned end time has passed. This domain rule is checked on every save; the client cannot override it with a cached `canEdit` value.
- The status check and scene write run in one SQL Server transaction. A parameterized `SELECT` with `UPDLOCK` holds an update lock on the lesson until commit. This serializes saves for the same lesson and prevents completion from committing between the status check and the scene save.
- Expected-version checks, the EF concurrency token, and the unique lesson index prevent silent overwrites. Concurrent insert collisions and EF update conflicts return `409 Lessons.WhiteboardVersionConflict`. Clients must reload and reconcile instead of blindly retrying the old scene.
- Invalid requests and conflicts do not modify an existing scene, version, or update timestamp.

## Behavior and limits

- One saved whiteboard is associated with each lesson through a unique `LessonId`.
- If no whiteboard exists, the endpoint returns an empty scene without creating a database record.
- Participants can read the scene for every lesson status. Completed, scheduled, cancelled, and missed lessons return `canEdit: false`.
- GET only reads data; it does not change the scene, its version, or its timestamp.
- The planned product policy is read-only availability for 24 hours after lesson completion. Expiration checks and automatic deletion are deferred, so this endpoint currently continues to return saved scenes beyond that period. The UI notice is outside this backend slice.
- PUT saves a complete scene snapshot. SignalR broadcasting, frontend save controls, automatic saving, and dedicated image upload/export are outside this slice.

## Errors

| Status | Code | Condition |
| --- | --- | --- |
| `400` | `Lessons.InvalidWhiteboardScene` | Missing, malformed, oversized, or structurally invalid scene in PUT. |
| `400` | `Request.Invalid` | Missing or negative `expectedVersion` in PUT. |
| `409` | `Lessons.WhiteboardVersionConflict` | Version mismatch or a concurrent save conflict. |
| `422` | `Lessons.WhiteboardReadOnly` | PUT for a lesson that is not `InProgress`. |
| `413` | HTTP request-size response | PUT body exceeds 16 MiB. |
| `401` | Authentication response | Missing or invalid bearer token; missing, malformed, or empty account subject. |
| `403` | Authorization response | Token has neither the `Tutor` nor `Student` role. |
| `404` | `Lessons.NotFoundForUser` | Lesson does not exist or the account is not a participant. |
| `404` | Routing response | The lesson route value is not a GUID. |

Authentication, routing, request-size, and framework model-binding responses do not necessarily contain the application's ProblemDetails `code` field.

## Flow

![Read lesson whiteboard sequence](diagrams/get-lesson-whiteboard.svg)

[Read PlantUML source](diagrams/get-lesson-whiteboard.puml)

![Save lesson whiteboard sequence](diagrams/save-lesson-whiteboard.svg)

[Save PlantUML source](diagrams/save-lesson-whiteboard.puml)

## Implementation and validation

- [Controller](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardController.cs)
- [Query](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardQuery.cs)
- [Handler](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardHandler.cs)
- [Response](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardResponse.cs)
- [Integration tests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardTests.cs)

Integration coverage includes both participant roles, empty and saved scenes, every lesson status, lesson isolation, missing/inaccessible lessons, authentication, unsupported roles, invalid route IDs, no-store headers, and unchanged persisted state.


Save implementation:

- [Controller](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/SaveLessonWhiteboard/SaveLessonWhiteboardController.cs)
- [Handler](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/SaveLessonWhiteboard/SaveLessonWhiteboardHandler.cs)
- [Scene validator](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/SaveLessonWhiteboard/WhiteboardSceneValidator.cs)
- [Integration tests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/LiveLessons/SaveLessonWhiteboard/SaveLessonWhiteboardTests.cs)
- [Domain unit tests](../../../../../TutoringManagementSystem/Tutoring.UnitTest/Lessons/LessonWhiteboardTests.cs)

Save tests cover creation and updating by both roles, reading the saved result as the other participant, server timestamps, empty scenes, files and deletion tombstones, invalid scenes and versions, every noneditable lesson status, missing/inaccessible lessons, authentication and roles, simultaneous first saves and updates, and completion committed during a save request. Rejected writes are checked for unchanged persisted state.
