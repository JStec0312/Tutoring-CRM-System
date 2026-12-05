import type { SaveLessonWhiteboardResponse } from './save-lesson-whiteboard-response';

// Plain data survives the native/WebView bridge; Error instances do not.
export type WhiteboardSaveResult =
  | { success: true; response: SaveLessonWhiteboardResponse }
  | { success: false; status: number; code: string };
