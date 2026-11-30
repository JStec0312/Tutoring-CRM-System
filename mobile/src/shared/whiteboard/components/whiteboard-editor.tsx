import { lazy, Suspense } from 'react';
import type { WhiteboardEditorProps } from '../types/whiteboard-editor-props';

// Keep Excalidraw and its scene utilities out of the server render.
const Editor = lazy(async () => {
  const module = await import('./whiteboard-editor-canvas');
  return { default: module.WhiteboardEditorCanvas };
});

export function WhiteboardEditor(props: WhiteboardEditorProps) {
  return <Suspense fallback={<p>Loading editor…</p>}><Editor {...props} /></Suspense>;
}
