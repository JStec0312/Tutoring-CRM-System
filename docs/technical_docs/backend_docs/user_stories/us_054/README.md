# US-054

> As a lesson participant, I want whiteboard changes to synchronize in real time so that both sides see the same work state.

## Current scope

The web whiteboard connects to the SignalR hub and joins the lesson group after its first opening. It displays connection and reconnection status, with a manual retry button after failure. Minimizing the dialog keeps the whiteboard mounted and the connection active.

Scene changes are not transmitted yet. Live scene synchronization, merging, reconnect state recovery and coordinated persistence remain to be implemented.
