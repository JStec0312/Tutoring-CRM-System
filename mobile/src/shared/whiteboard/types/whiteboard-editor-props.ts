import type { Collaborator, SocketId } from "@excalidraw/excalidraw/types";
import { LessonWhiteboardProps } from "./lesson-whiteboard-props";
import { WhiteboardScene } from "./whiteboard-scene";

export type WhiteboardEditorProps = LessonWhiteboardProps & {
  collaborators?: Map<SocketId, Collaborator>;
  moveCursor?: (x: number, y: number) => void;
  hideCursor?: () => void;
  initialScene: WhiteboardScene;
  initialVersion: number;
  canEdit: boolean;
  refreshScene?: () => Promise<{ scene: WhiteboardScene; version: number; canEdit: boolean }>;
};