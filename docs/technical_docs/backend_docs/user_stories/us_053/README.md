# US-053 — Lesson whiteboard

> As a student and tutor, we want to use a shared whiteboard so that we can write and draw during a lesson.

## Status

The backend read endpoint is implemented. It returns the saved scene, its version, and whether the lesson is currently editable. Saving scenes and real-time collaboration are not implemented by this endpoint; synchronization remains part of [US-054](../us_054/README.md).

## HTTP contract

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
- `canEdit`: `true` only when the lesson is `InProgress`. The planned lesson end time does not end an in-progress lesson automatically. This flag describes the read state; a future write endpoint must independently enforce the current lesson status.
- `updatedAtUtc`: last persisted scene timestamp, or `null` when no record exists.

The response uses `Cache-Control: no-store` so browsers and shared HTTP caches do not retain participant scenes. This does not prevent the application's authenticated TanStack Query cache from managing the response.

## Behavior and limits

- One saved whiteboard is associated with each lesson through a unique `LessonId`.
- If no whiteboard exists, the endpoint returns an empty scene without creating a database record.
- Participants can read the scene for every lesson status. Completed, scheduled, cancelled, and missed lessons return `canEdit: false`.
- The endpoint only reads data; it does not change the scene, its version, or its timestamp.
- The planned product policy is read-only availability for 24 hours after lesson completion. Expiration checks and automatic deletion are deferred, so this endpoint currently continues to return saved scenes beyond that period. The UI notice is outside this backend slice.
- This endpoint does not accept or broadcast changes, validate new scene content, or implement image upload/export.

## Errors

| Status | Code | Condition |
| --- | --- | --- |
| `401` | Authentication response | Missing or invalid bearer token; missing, malformed, or empty account subject. |
| `403` | Authorization response | Token has neither the `Tutor` nor `Student` role. |
| `404` | `Lessons.NotFoundForUser` | Lesson does not exist or the account is not a participant. |
| `404` | Routing response | The lesson route value is not a GUID. |

Authentication and routing responses do not necessarily contain the application's ProblemDetails `code` field.

## Flow

![Read lesson whiteboard sequence](diagrams/get-lesson-whiteboard.svg)

[PlantUML source](diagrams/get-lesson-whiteboard.puml)

## Implementation and validation

- [Controller](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardController.cs)
- [Query](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardQuery.cs)
- [Handler](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardHandler.cs)
- [Response](../../../../../TutoringManagementSystem/Tutoring.Api/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardResponse.cs)
- [Integration tests](../../../../../TutoringManagementSystem/Tutoring.IntegrationTests/Features/LiveLessons/GetLessonWhiteboard/GetLessonWhiteboardTests.cs)

Integration coverage includes both participant roles, empty and saved scenes, every lesson status, lesson isolation, missing/inaccessible lessons, authentication, unsupported roles, invalid route IDs, no-store headers, and unchanged persisted state.
