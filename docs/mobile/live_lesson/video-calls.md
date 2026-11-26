# Lesson video calls

Current implementation, reviewed on 2026-11-26. Both clients obtain credentials from the CRM API and connect directly to the same LiveKit lesson room. Microphone and camera start disabled.

**Both platforms keep the Room above navigation. Web and native differ in audio output, device permissions, and video rendering; the lesson screen only displays and controls the shared session.**

## Web versus native

| Area | Web | Native Android/iOS |
| --- | --- | --- |
| Session owner | Web VideoCallProvider above navigation | Native VideoCallProvider above navigation |
| LiveKit integration | livekit-client and @livekit/components-react | @livekit/react-native and native WebRTC |
| Route change | Provider, Room, and audio survive | Provider, Room, device state, and native audio survive |
| Audio output | One RoomAudioRenderer outside route content | Serialized AudioSession start/stop owned by the provider |
| Permissions | Browser capture prompts and autoplay restrictions | Android runtime permissions; iOS WebRTC system prompts |
| Controls | Microphone, camera, screen sharing, leave | Microphone, camera, front/back camera switch, leave |
| Background operation | Hiding the page does not trigger application disconnection | No explicit AppState-based disconnection, but no guaranteed background calling |
| PiP / global call toolbar | Neither implemented | No PiP; persistent Return to call / Leave call bar |

Switching Video / Whiteboard / Materials preserves the mounted call on both platforms: the shared screen uses display: none for the video panel. Whiteboard and Materials remain placeholders; there is no chat UI.

## Structure

![Web connection ownership](diagrams/video-call-architecture.svg)

[PlantUML source](diagrams/video-call-architecture.puml).

- [Web layout](../../../mobile/src/app/(app)/_layout.web.tsx): mounts the provider above tutor/student navigation.
- [Web provider](../../../mobile/src/shared/video-call/providers/video-call-provider.web.tsx): owns Room, active lesson, connection lifecycle, and persistent audio.
- [Web join component](../../../mobile/src/shared/video-call/components/lesson-video-call.web.tsx): fetches credentials and calls the provider.
- [Web room view](../../../mobile/src/shared/video-call/components/video-call-room.web.tsx): displays tracks and controls without creating another Room or audio renderer.
- [Native provider](../../../mobile/src/shared/video-call/providers/video-call-provider.native.tsx): owns the Room, audio lifecycle, connection errors, and active lesson.
- [Native join component](../../../mobile/src/shared/video-call/components/lesson-video-call.tsx): requests credentials and calls that provider.
- [Native room view](../../../mobile/src/shared/video-call/components/video-call-room.native.tsx): renders tracks and permission-aware controls using the provider's RoomContext.
- [Native call bar](../../../mobile/src/shared/video-call/components/active-call-bar.native.tsx): stays below navigation and provides role-specific return, leave, and error messages.

Platform-specific .web.tsx files keep browser dependencies out of the native implementation.

## Joining and presence

![Web join sequence](diagrams/join-video-call.svg)

[PlantUML source](diagrams/join-video-call.puml).

1. Before joining, the pre-call view checks GET /api/lessons/{lessonId}/video-call/presence using a five-second query interval while eligible. Hidden-page polling may be deferred. Failure shows unknown availability without blocking joining.
2. Join call sends POST /api/lessons/{lessonId}/video-call/join with no body. The backend checks authentication, Tutor/Student role, lesson participation, and InProgress status.
3. The response contains serverUrl, roomName, accessToken, and expiresAtUtc. Both participants receive access to room lesson-{lessonId:N}. Identity is the account GUID; display name is the profile username.
4. On web, the mutation calls provider.joinCall with lessonId, serverUrl, and accessToken. The provider creates Room, stores it in activeRoomRef, and awaits connect.
5. After successful connection, the view displays video tiles and controls; the provider mounts persistent audio. Presence checking stops when the pre-call view is removed.
6. On native, the mutation also calls its provider. That provider starts native audio before Room.connect, then exposes the same Room through the native RoomContext.

The CRM API signs tokens; conversation media flows through LiveKit rather than the CRM API. The API secret stays on the backend. The provider has no token-expiry timer that ends the call.

Unknown/inaccessible lessons return 404, unavailable statuses return 409, and authentication/role failures return 401/403. Presence checks count only the assigned counterpart's ACTIVE identity; missing rooms mean nobody is waiting, while service failure returns 503. See [US-056](../../technical_docs/backend_docs/user_stories/us_056/README.md) for backend details. Its older web microphone-start description predates this implementation; both devices now start off.

## Why hiding the web app preserves the call

![Tab switching, minimizing, and leaving](diagrams/web-call-visibility.svg)

[PlantUML source](diagrams/web-call-visibility.puml).

The provider stays mounted in the authenticated layout, and activeRoomRef keeps the Room object in memory. Switching browser tabs or minimizing the window normally changes visibility without destroying the React tree. Our code does not call disconnect on visibilitychange, blur, or pagehide.

Changing application routes may remove the lesson's video view, but the provider and RoomAudioRenderer remain outside that route. Returning to the same lesson reuses room and lessonId from the provider; mutation success is not the source of truth for an existing call.

Keeping the provider mounted does not guarantee execution after a page reload, tab closure, browser termination, network failure, or OS suspension. Native background calling also requires separate platform work.

## State and cleanup

![Web provider state](diagrams/web-call-state.svg)

[PlantUML source](diagrams/web-call-state.puml).

| Provider member | Role |
| --- | --- |
| activeRoomRef | Immediately identifies the pending/connected Room and prevents duplicate joins. |
| room, lessonId, isConnecting | Expose the current session to views. isConnecting covers Room.connect, not the preceding token request. |
| isMountedRef | Rejects a late join after provider unmount, such as a token response arriving after logout. |
| joinCall / leaveCall | Establish or clear and disconnect the session. |

A canceled connect result checks its Room identity before updating state. It disconnects its obsolete Room without restoring the canceled session or overwriting a newer one. Disconnected events from old Rooms are ignored.

Web leave controls disconnect the shared Room; its Disconnected event clears provider state and removes audio. Explicit leaveCall also clears and disconnects a pending candidate. Removing the authenticated layout, including logout, triggers provider cleanup. A fatal disconnection returns the UI to the pre-call flow; the provider currently retains no disconnect-reason message or separate reconnecting state.

On native, the lesson view and global bar both call provider.leaveCall. The provider serializes audio start/stop and room cleanup, including canceled attempts, so old cleanup cannot stop a newer session. Audio startup failure prevents connection; errors remain available in the global bar. Device permissions are still requested when enabling each device; denial leaves it off and offers app settings.

## Native navigation lifecycle

![Native call navigation and audio lifecycle](diagrams/native-call-lifecycle.svg)

[PlantUML source](diagrams/native-call-lifecycle.puml).

The authenticated native layout wraps its Stack and ActiveCallBar in VideoCallProvider. Navigating to Calendar may unmount LessonVideoCall and the video view, but leaves the provider, Room, microphone/camera tracks, and AudioSession active. Return to call opens the tutor/student live-lesson route and displays the same session without another token request.

Leave or logout clears and disconnects the session and stops audio. During connection, the bar also allows cancellation. This handles navigation inside the app; Android/iOS background calling after Home still requires separate OS integration.

## Known gaps

- **End lesson does not currently terminate an existing provider-owned call on either platform.** The [tutor action](../../../mobile/src/features/tutor/live-lesson/components/active-lesson-room.tsx) updates CRM status without calling leaveCall; the [backend handler](../../../TutoringManagementSystem/Tutoring.Api/Features/Tutors/SetLessonStatus/SetLessonStatusHandler.cs) does not remove LiveKit participants. New joins are rejected after completion, but removing the lesson view does not remove either platform's provider.
- Web still has no global return/leave toolbar. Native now provides one.
- PiP, guaranteed native background calling, and native screen sharing remain unimplemented.
- Actual media continuity, device routing, and background behavior still require browser/device verification.

## Verification

[Provider tests](../../../mobile/tests/shared/video-call/video-call-provider.web.test.tsx) cover persistence across view replacement, visibility events, leave/unmount, delayed and duplicate joins, cancellation, retry, and fatal disconnection. [Presence tests](../../../mobile/tests/shared/video-call/call-presence.test.tsx) cover the pre-call flow; [native view tests](../../../mobile/tests/shared/video-call/video-call-room.native.test.tsx) cover device permissions. [Native provider tests](../../../mobile/tests/shared/video-call/video-call-provider.native.test.tsx) cover navigation persistence, global controls, audio ordering, logout, cancellation, duplicate joins, and failures.

Current verification passed TypeScript, Android/web JavaScript exports, and focused lint of the changed call files. The full frontend suite passed 197 of 199 tests, including all 12 native provider/bar regressions; the two failures concern unchanged portal-role mapping tests. Full lint still has three unrelated student-calendar memoization errors. Mocked SDK tests verify session ownership and cleanup, not real device media or OS background execution; no physical-device or native binary build verification was performed.

Diagrams have editable .puml sources and rendered SVGs. Regenerate from this directory:

```powershell
java -jar <path-to-plantuml.jar> -tsvg -charset UTF-8 "diagrams/*.puml"
```
