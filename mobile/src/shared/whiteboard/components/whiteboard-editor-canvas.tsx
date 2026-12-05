import { useCallback, useEffect, useRef, useState } from 'react';
import type { KeyboardEvent, MouseEvent } from 'react';
import { Excalidraw } from '@excalidraw/excalidraw';
import type { ExcalidrawImperativeAPI, ExcalidrawProps } from '@excalidraw/excalidraw/types';
import type { WhiteboardEditorProps } from '../types/whiteboard-editor-props';
import { useWhiteboardAutosave } from '../hooks/use-whiteboard-autosave';

export function WhiteboardEditorCanvas(props: WhiteboardEditorProps) {
  const { lessonId, initialScene, canEdit, collaborators, moveCursor, hideCursor, onReady } = props;
  const [scene] = useState(() => ({
    ...initialScene,
    appState: {
      activeTool: { type: 'freedraw' as const, locked: true, lastActiveTool: null, customType: null },
      penMode: false,
    },
    scrollToContent: true,
  }));
  const [editorApi, setEditorApi] = useState<ExcalidrawImperativeAPI | null>(null);
  const containerRef = useRef<HTMLDivElement>(null);
  const cursorTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  const latestPointer = useRef({ x: 0, y: 0 });
  const actions = useRef({ moveCursor, hideCursor, onReady });
  const save = useWhiteboardAutosave(editorApi, props);

  useEffect(() => {
    actions.current = { moveCursor, hideCursor, onReady };
  }, [moveCursor, hideCursor, onReady]);

  const clearCursor = useCallback(() => {
    clearTimeout(cursorTimer.current);
    cursorTimer.current = undefined;
    void actions.current.hideCursor?.().catch(() => undefined);
  }, []);

  function handlePointerUpdate({ pointer }: Parameters<NonNullable<ExcalidrawProps['onPointerUpdate']>>[0]) {
    if (!actions.current.moveCursor) return;
    latestPointer.current = { x: pointer.x, y: pointer.y };
    if (cursorTimer.current !== undefined) return;

    // Limit calls before crossing the native/WebView bridge.
    cursorTimer.current = setTimeout(() => {
      cursorTimer.current = undefined;
      const { x, y } = latestPointer.current;
      void actions.current.moveCursor?.(x, y).catch(() => undefined);
    }, 100);
  }

  useEffect(() => {
    if (editorApi && collaborators) editorApi.updateScene({ collaborators: new Map(collaborators) });
  }, [editorApi, collaborators]);

  useEffect(() => {
    if (editorApi) void actions.current.onReady?.().catch(() => undefined);
  }, [editorApi]);

  useEffect(() => {
    const dialog = containerRef.current?.closest('dialog');
    dialog?.addEventListener('close', clearCursor);
    window.addEventListener('blur', clearCursor);
    return () => {
      dialog?.removeEventListener('close', clearCursor);
      window.removeEventListener('blur', clearCursor);
      clearCursor();
    };
  }, [clearCursor]);
  const { trackPointerUp, cancelPointer } = save;
  useEffect(() => {
    // Capture can move between elements while the pen is still down.
    // Only actual release/cancellation ends the gesture, including outside the canvas.
    function release(event: PointerEvent) { trackPointerUp(event.pointerId); }
    function cancel(event: PointerEvent) { cancelPointer(event.pointerId); }
    window.addEventListener('pointerup', release, true);
    window.addEventListener('pointercancel', cancel, true);
    return () => {
      window.removeEventListener('pointerup', release, true);
      window.removeEventListener('pointercancel', cancel, true);
    };
  }, [trackPointerUp, cancelPointer]);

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
  if (save.status === 'saving') saveLabel = 'Saving…';

  let errorMessage = '';
  if (save.error) {
    errorMessage = 'Could not save the whiteboard. Your local drawing is still open.';
    if (save.error.status === 409) {
      errorMessage = 'The whiteboard changed on the server. Your local drawing is preserved. Automatic merging could not finish. Try saving again.';
    } else if (save.readOnly) {
      errorMessage = 'The lesson has ended. The whiteboard can no longer be saved.';
    }
  }

  return <div className="lesson-whiteboard-content">
    <div className="lesson-whiteboard-actions">
      <button type="button" className="lesson-whiteboard-button"
        disabled={!editorApi || !canEdit || save.status === 'saving' || save.readOnly}
        onClick={save.handleSave}>{saveLabel}</button>
      <span role="status">{save.status === 'saved' && 'Last save completed.'}</span>
      {!canEdit && <span>Read-only whiteboard.</span>}
    </div>
    {errorMessage && <p role="alert">{errorMessage}</p>}
    <div className="lesson-whiteboard-editor" ref={containerRef}
      onKeyDownCapture={handleEditorKeyDown}
      onDoubleClickCapture={handleEditorDoubleClick}
      onPointerDownCapture={event => save.trackPointerDown(event.pointerId)}
      onPointerUpCapture={event => save.trackPointerUp(event.pointerId)}
      onPointerCancel={event => {
        save.cancelPointer(event.pointerId);
        clearCursor();
      }}
      onPointerLeave={clearCursor}
    >
      <Excalidraw
        name={lessonId}
        excalidrawAPI={setEditorApi}
        initialData={scene}
        viewModeEnabled={!canEdit || save.readOnly}
        onPaste={handlePaste}
        onLinkOpen={(_element, event) => event.preventDefault()}
        onChange={(elements, _appState, files) => save.handleChange(elements, files)}
        onPointerDown={save.handlePointerDown}
        onPointerUp={save.handlePointerUp}
        onPointerUpdate={handlePointerUpdate}
      />
    </div>
  </div>;
}
