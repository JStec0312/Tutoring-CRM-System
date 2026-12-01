# US-054 — Shared lesson whiteboard

> As a lesson participant, I want whiteboard changes to synchronize in real time so that both sides see the same work state.

## Implemented flow

The web editor saves completed freehand strokes through the existing HTTP endpoint. Saves are sequential; only the latest completed snapshot waits in the queue. Other editing operations still use the Save whiteboard button.

After the transaction commits, `SaveLessonWhiteboardHandler` broadcasts `WhiteboardUpdated` to `whiteboard:{lessonId:N}` through `IHubContext<LessonWhiteboardHub>`. The payload contains `lessonId`, `sceneJson`, `version`, and `updatedAtUtc`. Both the author and other connected participants receive it. A notification failure is logged and bounded by a five-second timeout; it does not undo a successful database save. Delivery is best effort, without an outbox.

The client subscribes before connecting, joins the authorized lesson group and refreshes the persisted scene after each join, including reconnect. It ignores events for another lesson/session and older or duplicate versions. The editor merges elements with Excalidraw reconciliation, retains deletion markers and image files, and applies remote changes without adding them to undo history or triggering a save. Remote rendering waits until pointer interaction ends.

Before every save, the completed local snapshot is merged with the newest known server snapshot. A version conflict causes a fresh GET and at most two automatic retries with merged elements. An older HTTP response cannot roll back a newer event version. Other failures pause autosave, preserve the open editor and allow an explicit retry. The backend still enforces participant access, an in-progress lesson, scene validation and optimistic concurrency. Concurrent edits of the same element use Excalidraw's deterministic resolution; both intentions are not necessarily retained.

Minimizing the dialog preserves the editor and connection. Leaving the screen discards queued work; an already-sent request may still complete. There is no durable offline queue, guaranteed notification delivery, or live stroke preview.

## Cursor events (backend)

After a successful `JoinLesson`, call `MoveCursor(x, y)` with finite scene coordinates or `HideCursor()`. Only peers in the joined lesson receive `CursorMoved({ participantId, x, y })` and `CursorHidden(participantId)`. Disconnect also sends `CursorHidden`. The ID identifies the connection. Rejoin after reconnecting.

Moving or hiding before joining fails with `Lessons.WhiteboardNotJoined`. Switching lessons on the same connection fails with `Lessons.WhiteboardAlreadyJoined`. Cursor presence is available to authorized viewers, is transient and does not change the stored scene version. The web editor sends the latest scene coordinates at the interval configured in the frontend (EXPO_PUBLIC_WHITEBOARD_CURSOR_INTERVAL_MS, default 300 ms) and renders remote pointers via Excalidraw collaborators. Leaving or minimizing the board hides the pointer.

## Sequence

```mermaid
sequenceDiagram
    participant Editor
    participant API
    participant Database
    participant Hub
    participant Peer
    Peer->>Hub: JoinLesson
    Peer->>API: GET current scene after joining
    Editor->>API: Save completed scene and expectedVersion
    API->>Database: Validate, save and commit
    API->>Hub: WhiteboardUpdated for lesson group
    Hub-->>Peer: Scene and version
    Peer->>Peer: Merge elements and update editor
    API-->>Editor: Accepted version
```

## Verification

- Frontend tests cover save queuing, deferred updates during drawing, monotonic versions, conflict retry limits, event filtering and reconnect refresh.
- Real Excalidraw reconciliation tests cover independent elements, deletion, equal-version resolution and image-file retention.
- Backend integration coverage connects a real SignalR WebSocket, joins the lesson, verifies the saved event and checks that a rejected conflict emits no update.
- Real-browser simultaneous editing and interrupted-network scenarios still require manual verification.
