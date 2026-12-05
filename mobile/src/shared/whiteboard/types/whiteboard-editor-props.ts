import type { Collaborator, SocketId } from '@excalidraw/excalidraw/types';
import type { LessonWhiteboardProps } from './lesson-whiteboard-props';
import type { WhiteboardScene } from './whiteboard-scene';
import type { SaveLessonWhiteboardRequest } from './save-lesson-whiteboard-request';
import type { WhiteboardSaveResult } from './whiteboard-save-result';

export type WhiteboardEditorProps = LessonWhiteboardProps & {
  initialScene: WhiteboardScene;
  initialVersion: number;
  canEdit: boolean;
  collaborators?: [SocketId, Collaborator][];
  saveScene: (request: SaveLessonWhiteboardRequest) => Promise<WhiteboardSaveResult>;
  refreshScene?: () => Promise<{ scene: WhiteboardScene; version: number; canEdit: boolean } | null>;
  moveCursor?: (x: number, y: number) => Promise<void>;
  hideCursor?: () => Promise<void>;
  onDirtyChange?: (dirty: boolean) => Promise<void>;
  onReady?: () => Promise<void>;
};
