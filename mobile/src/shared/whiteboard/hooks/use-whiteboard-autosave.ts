import { useCallback, useEffect, useRef, useState } from 'react';
import { CaptureUpdateAction, hashElementsVersion } from '@excalidraw/excalidraw';
import type { ExcalidrawImperativeAPI } from '@excalidraw/excalidraw/types';
import { mergeWhiteboardScenes } from '../realtime/merge-whiteboard-scenes';
import type { WhiteboardEditorProps } from '../types/whiteboard-editor-props';
import type { WhiteboardScene } from '../types/whiteboard-scene';

type SaveError = { status: number; code: string };

export function useWhiteboardAutosave(editorApi: ExcalidrawImperativeAPI | null, props: WhiteboardEditorProps) {
  const { initialScene, initialVersion, canEdit, saveScene, refreshScene, onDirtyChange } = props;
  const [status, setStatus] = useState<'idle' | 'saving' | 'saved' | 'error'>('idle');
  const [error, setError] = useState<SaveError | null>(null);
  const server = useRef({ scene: initialScene, version: initialVersion });
  const appliedVersion = useRef(initialVersion);
  const mounted = useRef(false);
  const editable = useRef(canEdit);
  const drawing = useRef(false);
  const pointers = useRef(new Set<number>());
  const beforeDrawing = useRef<string | null>(null);
  const beforeDrawingHash = useRef<number | null>(null);
  const observedScene = useRef<string | null>(null);
  const observedContent = useRef<{ hash: number; files: WhiteboardScene['files'] } | null>(null);
  const pending = useRef<{ json: string; revision: number } | null>(null);
  const revision = useRef(0);
  const saving = useRef(false);
  const paused = useRef(false);
  const dirty = useRef(false);
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const readOnly = error?.code === 'Lessons.WhiteboardReadOnly';

  useEffect(() => { editable.current = canEdit; }, [canEdit]);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
      pending.current = null;
      clearTimeout(timer.current);
    };
  }, []);

  function reportDirty(value: boolean) {
    if (dirty.current === value) return;
    dirty.current = value;
    void onDirtyChange?.(value).catch(() => undefined);
  }

  function getSceneJson() {
    if (!editorApi) return null;
    return JSON.stringify({ elements: editorApi.getSceneElementsIncludingDeleted(), files: editorApi.getFiles() });
  }

  const applyServerScene = useCallback(() => {
    if (!editorApi || drawing.current || pointers.current.size > 0 || appliedVersion.current >= server.current.version) return;
    const startedAt = Date.now();
    const merged = mergeWhiteboardScenes({
      elements: editorApi.getSceneElementsIncludingDeleted(), files: editorApi.getFiles(),
    }, server.current.scene);
    // updateScene emits onChange too; receiving a remote scene is not a local edit.
    observedScene.current = JSON.stringify(merged);
    appliedVersion.current = server.current.version;
    editorApi.addFiles(Object.values(merged.files ?? {}));
    editorApi.updateScene({ elements: merged.elements, captureUpdate: CaptureUpdateAction.NEVER });
    if (process.env.NODE_ENV === 'development') {
      console.info(`[whiteboard] Applied version ${server.current.version} in ${Date.now() - startedAt}ms`);
    }
  }, [editorApi]);

  useEffect(() => {
    if (initialVersion > server.current.version) {
      server.current = { scene: initialScene, version: initialVersion };
    }
    applyServerScene();
  }, [initialScene, initialVersion, applyServerScene]);

  async function savePendingScenes() {
    if (saving.current) return;
    saving.current = true;
    setStatus('saving');
    setError(null);
    let conflictRetries = 0;
    try {
      while (mounted.current && editable.current && pending.current) {
        setStatus('saving');
        const snapshot = pending.current;
        const preparedAt = Date.now();
        const sceneToSave = mergeWhiteboardScenes(JSON.parse(snapshot.json) as WhiteboardScene, server.current.scene);
        pending.current = null;
        let failure: SaveError;
        try {
          const sceneJson = JSON.stringify(sceneToSave);
          const sentAt = Date.now();
          const result = await saveScene({ sceneJson, expectedVersion: server.current.version });
          if (process.env.NODE_ENV === 'development') {
            console.info(`[whiteboard] Save: prepare ${sentAt - preparedAt}ms, bridge + HTTP ${Date.now() - sentAt}ms, ${sceneJson.length} characters`);
          }
          if (!mounted.current) return;
          if (result.success) {
            if (result.response.version > server.current.version) {
              server.current = { scene: sceneToSave, version: result.response.version };
            }
            applyServerScene();
            conflictRetries = 0;
            if (!pending.current && !drawing.current && revision.current === snapshot.revision) reportDirty(false);
            if (!pending.current) setStatus('saved');
            continue;
          }
          failure = result;
        } catch {
          failure = { status: 0, code: 'Whiteboard.SaveFailed' };
        }
        if (!mounted.current) return;
        if (failure.status === 409 && refreshScene && conflictRetries < 2) {
          conflictRetries += 1;
          try {
            const latest = await refreshScene();
            if (!mounted.current) return;
            if (latest && !latest.canEdit) {
              failure = { status: 403, code: 'Lessons.WhiteboardReadOnly' };
              editable.current = false;
            } else if (latest) {
              if (latest.version > server.current.version) server.current = { scene: latest.scene, version: latest.version };
              if (!pending.current) pending.current = snapshot;
              applyServerScene();
              continue;
            }
          } catch {
            // The local drawing stays open when refresh fails.
          }
        }
        paused.current = true;
        pending.current = null;
        setError(failure);
        setStatus('error');
        break;
      }
    } finally {
      saving.current = false;
    }
  }

  function queueSave(json: string) {
    if (!mounted.current || !editable.current || readOnly) return;
    pending.current = { json, revision: revision.current };
    reportDirty(true);
    void savePendingScenes();
  }

  function handleSave() {
    const json = getSceneJson();
    if (json === null || readOnly) return;
    clearTimeout(timer.current);
    paused.current = false;
    queueSave(json);
  }

  function handleChange(elements: WhiteboardScene['elements'], files: WhiteboardScene['files']) {
    const hash = hashElementsVersion(elements ?? []);
    // Excalidraw updates every pointer move. Serialize the completed stroke on release.
    if (drawing.current) {
      if (editable.current && !readOnly && hash !== beforeDrawingHash.current) {
        reportDirty(true);
      }
      return;
    }
    if (observedContent.current?.hash === hash && observedContent.current.files === files) {
      return;
    }
    observedContent.current = { hash, files };
    const json = JSON.stringify({ elements, files });
    if (observedScene.current === json) return;
    const previous = observedScene.current;
    observedScene.current = json;
    if (previous === null || !editable.current || readOnly) return;
    revision.current += 1;
    reportDirty(true);
    clearTimeout(timer.current);
    // Also saves toolbar actions (undo, delete, color changes) without a canvas gesture.
    if (!drawing.current && !paused.current) timer.current = setTimeout(() => queueSave(json), 500);
  }

  function handlePointerDown() {
    if (drawing.current) return;
    clearTimeout(timer.current);
    drawing.current = true;
    beforeDrawing.current = getSceneJson();
    beforeDrawingHash.current = hashElementsVersion(editorApi?.getSceneElementsIncludingDeleted() ?? []);
  }

  function handlePointerUp() {
    if (!drawing.current || pointers.current.size > 0) return;
    queueMicrotask(() => {
      // Excalidraw finalizes its element after its own pointer-up callback.
      if (!mounted.current || !drawing.current || pointers.current.size > 0) return;
      const previous = beforeDrawing.current;
      beforeDrawing.current = null;
      drawing.current = false;
      const completed = getSceneJson();
      applyServerScene();
      if (previous !== null && completed !== null && completed !== previous && editable.current) {
        revision.current += 1;
        reportDirty(true);
        if (!paused.current) queueSave(completed);
      }
    });
  }

  function trackPointerDown(pointerId: number) {
    pointers.current.add(pointerId);
  }

  function trackPointerUp(pointerId: number) {
    if (!pointers.current.delete(pointerId)) return;
    handlePointerUp();
  }

  function cancelPointer(pointerId: number) {
    if (!pointers.current.delete(pointerId)) return;
    handlePointerUp();
  }

  return { status, error, readOnly, handleSave, handleChange, handlePointerDown, handlePointerUp, trackPointerDown, trackPointerUp, cancelPointer };
}
