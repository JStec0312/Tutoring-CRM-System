import { LessonWhiteboardProps } from "./lesson-whiteboard-props";
import { WhiteboardScene } from "./whiteboard-scene";

export type WhiteboardEditorProps = LessonWhiteboardProps & {
  initialScene: WhiteboardScene;
  initialVersion: number;
  canEdit: boolean;
};