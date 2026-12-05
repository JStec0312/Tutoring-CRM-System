'use dom';

import type { DOMProps } from 'expo/dom';
import type { WhiteboardEditorProps } from '../types/whiteboard-editor-props';
import { WhiteboardEditorCanvas } from './whiteboard-editor-canvas';

// eslint-disable-next-line import/no-unresolved -- Metro resolves this conditional CSS export.
import '@excalidraw/excalidraw/index.css';
import './lesson-whiteboard.css';

export default function WhiteboardSurface({ dom: _dom, ...props }: WhiteboardEditorProps & { dom?: DOMProps }) {
  return <div className="lesson-whiteboard-surface"><WhiteboardEditorCanvas {...props} /></div>;
}
