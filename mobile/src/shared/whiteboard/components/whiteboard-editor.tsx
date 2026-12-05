import { useEffect, useState } from 'react';
import type { WhiteboardEditorProps } from '../types/whiteboard-editor-props';

type EditorComponent = typeof import('./whiteboard-editor-canvas').WhiteboardEditorCanvas;

export function WhiteboardEditor(props: WhiteboardEditorProps) {
  const [Editor, setEditor] = useState<EditorComponent | null>(null);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let disposed = false;

    // Excalidraw needs the browser DOM. Do not load it during server rendering.
    import('./whiteboard-editor-canvas').then(module => {
      if (!disposed) setEditor(() => module.WhiteboardEditorCanvas);
    }).catch(error => {
      if (!disposed) {
        console.error('Could not load the whiteboard editor.', error);
        setFailed(true);
      }
    });

    return () => { disposed = true; };
  }, [attempt]);

  function retry() {
    setFailed(false);
    setAttempt(value => value + 1);
  }

  if (failed) {
    return <div role="alert">
      <p>Could not load the whiteboard editor.</p>
      <button type="button" className="lesson-whiteboard-button" onClick={retry}>Try again</button>
    </div>;
  }

  if (!Editor) return <p>Loading editor…</p>;
  return <Editor {...props} />;
}
