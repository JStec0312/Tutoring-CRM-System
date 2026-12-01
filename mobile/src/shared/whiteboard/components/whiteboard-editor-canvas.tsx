import { useCallback, useEffect, useRef, useState } from "react";
import type { KeyboardEvent, MouseEvent } from "react";
import type { WhiteboardEditorProps } from "../types/whiteboard-editor-props";
import type { ExcalidrawImperativeAPI, ExcalidrawProps } from "@excalidraw/excalidraw/types";
import { useSaveLessonWhiteboard } from "../hooks/se-save-lesson-whiteboard";
import { ApiError } from "@/shared/api/api-error";

import { Excalidraw, CaptureUpdateAction } from '@excalidraw/excalidraw';
import { mergeWhiteboardScenes } from '../realtime/merge-whiteboard-scenes';
import type { WhiteboardScene } from '../types/whiteboard-scene';

export function WhiteboardEditorCanvas({
  lessonId,
  initialScene,
  initialVersion,
  canEdit,
  refreshScene,
  collaborators, moveCursor, hideCursor,
}: WhiteboardEditorProps) {
  const [scene] = useState(initialScene);
  const [editorApi, setEditorApi] =
    useState<ExcalidrawImperativeAPI | null>(null);

  const containerRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (editorApi && collaborators) editorApi.updateScene({ collaborators });
  }, [editorApi, collaborators]);

  useEffect(() => {
    if (!hideCursor) return;
    const dialog = containerRef.current?.closest('dialog');
    dialog?.addEventListener('close', hideCursor);
    window.addEventListener('blur', hideCursor);
    return () => {
      dialog?.removeEventListener('close', hideCursor);
      window.removeEventListener('blur', hideCursor);
      hideCursor();
    };
  }, [hideCursor]);

  const serverRef = useRef({ scene: initialScene, version: initialVersion });
  const pointerDownRef = useRef(false);
  const appliedVersionRef = useRef(initialVersion);
  const canEditRef = useRef(canEdit);
  useEffect(() => {
    canEditRef.current = canEdit;
  }, [canEdit]);
  const versionRef = useRef(initialVersion); // last known version of the whiteboard from the server
  const savingRef = useRef(false); // indicates if a save operation is currently in progress
  const save = useSaveLessonWhiteboard(lessonId); // hook for saving the whiteboard to the server

  const hasConflict = // indicates if there is a version conflict with the server
    save.error instanceof ApiError &&
    save.error.status === 409;

  const isReadOnlyError = // indicates if the whiteboard is read-only due to server restrictions
    save.error instanceof ApiError &&
    save.error.code === 'Lessons.WhiteboardReadOnly';

  const mountedRef = useRef(false); // indicates if the component is currently mounted
  const pendingSceneRef = useRef<string | null>(null); // Last scene that is pending to be saved to the server
  const sceneBeforeDrawingRef = useRef<string | null>(null); // Scene state before the current drawing action
  const autosavePausedRef = useRef(false); // Indicates if autosave is currently paused due to an error

  // When the component mounts, set mountedRef to true and clear pending scenes on unmount
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      pendingSceneRef.current = null;
    };
  }, []);

  // Returns the current scene as a JSON string, or null if the editor API is not available
  function getSceneJson() {
    if (!editorApi) {
      return null;
    }
    // stringifies the object from the excalidraw editor API
    return JSON.stringify({
      elements: editorApi.getSceneElementsIncludingDeleted(),
      files: editorApi.getFiles(),
    });
  }

  const applyServerScene = useCallback(() => {
    if (!editorApi || pointerDownRef.current || appliedVersionRef.current >= serverRef.current.version) {
      return;
    }
    const merged = mergeWhiteboardScenes({
      elements: editorApi.getSceneElementsIncludingDeleted(),
      files: editorApi.getFiles(),
    }, serverRef.current.scene);
    editorApi.addFiles(Object.values(merged.files ?? {}));
    editorApi.updateScene({ elements: merged.elements, captureUpdate: CaptureUpdateAction.NEVER });
    appliedVersionRef.current = serverRef.current.version;
  }, [editorApi]);

  useEffect(() => {
    if (initialVersion > serverRef.current.version) {
      serverRef.current = { scene: initialScene, version: initialVersion };
      versionRef.current = initialVersion;
    }
    applyServerScene();
  }, [initialScene, initialVersion, applyServerScene]);

  async function savePendingScenes() {
    if (savingRef.current) {
      return;
    }

    savingRef.current = true;
    let conflictRetries = 0;
    try {
      while (mountedRef.current && canEditRef.current && pendingSceneRef.current !== null) {
        // Merge with the latest accepted snapshot before using its version.
        const sceneToSave = mergeWhiteboardScenes(
          JSON.parse(pendingSceneRef.current) as WhiteboardScene,
          serverRef.current.scene,
        );
        const sceneJson = JSON.stringify(sceneToSave);
        pendingSceneRef.current = null;
        try {
          const response = await save.mutateAsync({
            sceneJson,
            expectedVersion: versionRef.current,
          });
          if (!mountedRef.current) {
            return;
          }
          // A newer hub event may have arrived before this HTTP response.
          if (response.version > serverRef.current.version) {
            serverRef.current = { scene: sceneToSave, version: response.version };
          }
          versionRef.current = Math.max(versionRef.current, response.version);
          applyServerScene();
          conflictRetries = 0;
        } catch (error) {
          if (!mountedRef.current) {
            return;
          }
          if (error instanceof ApiError && error.status === 409 && refreshScene && conflictRetries < 2) {
            conflictRetries += 1;
            try {
              const latest = await refreshScene();
              if (!mountedRef.current) {
                return;
              }
              if (!latest.canEdit) {
                throw new Error('The whiteboard is read-only.');
              }
              if (latest.version > serverRef.current.version) {
                serverRef.current = { scene: latest.scene, version: latest.version };
              }
              versionRef.current = Math.max(versionRef.current, latest.version);
              // Prefer the latest completed local snapshot over the failed one.
              if (pendingSceneRef.current === null) {
                pendingSceneRef.current = sceneJson;
              }
              applyServerScene();
              continue;
            } catch {
              // Refresh failed: preserve the editor and require an explicit retry.
            }
          }
          autosavePausedRef.current = true;
          pendingSceneRef.current = null;
          break;
        }
      }
    } finally {
      savingRef.current = false;
    }
  }

  function queueSave(sceneJson: string) {
    // Queue a scene for saving, unless the component is unmounted or editing is not allowed
    if (!mountedRef.current || !canEditRef.current || isReadOnlyError) {
      return;
    }

    // Each snapshot includes all completed strokes, so only the latest is needed.
    pendingSceneRef.current = sceneJson;
    void savePendingScenes();
  }
  // Handles the explicit save action triggered by the user
  function handleSave() {
    const sceneJson = getSceneJson();
    if (sceneJson === null || isReadOnlyError) {
      return;
    }

    autosavePausedRef.current = false;
    queueSave(sceneJson);
  }
  // Handles the pointer down event, capturing the scene before drawing begins
  const handlePointerDown: ExcalidrawProps['onPointerDown'] = (activeTool) => {
    pointerDownRef.current = true;
    sceneBeforeDrawingRef.current = null;
    if (!canEdit) {
      return;
    }

    sceneBeforeDrawingRef.current = getSceneJson();
  };
  // Handles the pointer up event, finalizing the drawing and queuing a save if necessary
  const handlePointerUp: ExcalidrawProps['onPointerUp'] = () => {
    const sceneBeforeDrawing = sceneBeforeDrawingRef.current;
    sceneBeforeDrawingRef.current = null;

    queueMicrotask(() => {
      if (!mountedRef.current) {
        return;
      }
      pointerDownRef.current = false;
      const completedScene = getSceneJson();
      applyServerScene();
      if (!autosavePausedRef.current && sceneBeforeDrawing !== null &&
          completedScene !== null && completedScene !== sceneBeforeDrawing) {
        // Queue the completed snapshot, never a later in-progress stroke.
        queueSave(completedScene);
      }
    });
  };

  function handleEditorKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const target = event.target;
    if (!(target instanceof HTMLElement) ||
        target.closest('input, textarea, select, [contenteditable="true"]') ||
        event.ctrlKey || event.metaKey || event.altKey) {
      return;
    }

    const key = event.key.toLowerCase();
    const isTextShortcut = key === 't' || key === '8';
    const isLaserShortcut = key === 'k';
    const isCanvasEnter = key === 'enter' &&
      (target instanceof HTMLCanvasElement || target.classList.contains('excalidraw'));
    if (isTextShortcut || isLaserShortcut || isCanvasEnter) {
      event.preventDefault();
      event.stopPropagation();
    }
  }

  const handlePaste: ExcalidrawProps['onPaste'] = (data) => {
    if (data.text || data.elements?.some(element => element.type === 'text')) {
      return false;
    }
    return true;
  };

  function handleEditorDoubleClick(event: MouseEvent<HTMLDivElement>) {
    if (event.target instanceof HTMLCanvasElement) {
      event.preventDefault();
      event.stopPropagation();
    }
  }

  let saveLabel = 'Save whiteboard';

  if (save.isPending) {
    saveLabel = 'Saving…';
  }

  let errorMessage = '';

  if (save.isError) {
    errorMessage =
      'Could not save the whiteboard. Your local drawing is still open.';

    if (hasConflict) {
      errorMessage =
        'The whiteboard changed on the server. Your local drawing is preserved. Automatic merging could not finish. Try saving again.';
    } else if (isReadOnlyError) {
      errorMessage =
        'The lesson has ended. The whiteboard can no longer be saved.';
    }
  }

  return (
    <div className="lesson-whiteboard-content">
      <div className="lesson-whiteboard-actions">
        <button
          type="button"
          className="lesson-whiteboard-button"
          disabled={
            !editorApi ||
            !canEdit ||
            save.isPending ||
            isReadOnlyError
          }
          onClick={handleSave}
        >
          {saveLabel}
        </button>

        <span role="status">
          {save.isSuccess && 'Last save completed.'}
        </span>

        {!canEdit && <span>Read-only whiteboard.</span>}
      </div>

      {errorMessage && <p role="alert">{errorMessage}</p>}

      <div
        className="lesson-whiteboard-editor"
        onKeyDownCapture={handleEditorKeyDown}
        ref={containerRef}
        onPointerLeave={hideCursor}
        onPointerCancel={hideCursor}
        onDoubleClickCapture={handleEditorDoubleClick}
      >
          <Excalidraw
            onPaste={handlePaste}
            onPointerUpdate={({ pointer }) => moveCursor?.(pointer.x, pointer.y)}
            onPointerDown={handlePointerDown}
            onPointerUp={handlePointerUp}
            name={lessonId}
            excalidrawAPI={setEditorApi}
            initialData={{
              ...scene,
              scrollToContent: true,
            }}
            viewModeEnabled={!canEdit || isReadOnlyError}
          />
      </div>
    </div>
  );
}