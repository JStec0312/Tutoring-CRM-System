# US-054

> As a lesson participant, I want whiteboard changes to synchronize in real time so that both sides see the same work state.

## Current scope

The web whiteboard connects to the SignalR hub and joins the lesson group after its first opening. It displays connection and reconnection status, with a manual retry button after failure. Minimizing the dialog keeps the whiteboard mounted and the connection active.

Completed freehand strokes are saved through the existing HTTP endpoint after pointer release. Saves run sequentially; while a request is pending, the latest completed scene is queued with the next server version. A failed save pauses autosave until an explicit retry; version conflicts and read-only errors still block saving. Other editing operations use the Save whiteboard button.

Scene changes are not transmitted over SignalR yet. Live scene synchronization, merging, reconnect state recovery and coordinated persistence remain to be implemented.
