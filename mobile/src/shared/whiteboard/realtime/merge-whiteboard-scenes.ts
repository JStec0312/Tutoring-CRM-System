import { reconcileElements, restoreElements } from '@excalidraw/excalidraw';
import type { AppState } from '@excalidraw/excalidraw/types';
import type { WhiteboardScene } from '../types/whiteboard-scene';

// Called for completed snapshots, independently of selection or pointer state.
export function mergeWhiteboardScenes(local: WhiteboardScene, remote: WhiteboardScene): WhiteboardScene {
  const localElements = restoreElements(local.elements ?? [], null);
  const remoteElements = restoreElements(remote.elements ?? [], null);
  return {
    elements: reconcileElements(
      localElements,
      remoteElements as unknown as Parameters<typeof reconcileElements>[1],
      {} as AppState,
    ),
    files: { ...remote.files, ...local.files },
  };
}
