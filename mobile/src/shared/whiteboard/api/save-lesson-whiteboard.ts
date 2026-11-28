import { ApiClient } from "@/shared/api/api-client";
import { SaveLessonWhiteboardRequest } from "../types/save-lesson-whiteboard-request";
import { SaveLessonWhiteboardResponse } from "../types/save-lesson-whiteboard-response";

export function saveLessonWhiteboard(
  api: ApiClient,
  lessonId: string,
  request: SaveLessonWhiteboardRequest,
) {
  return api.put<SaveLessonWhiteboardResponse>(
    `/api/lessons/${encodeURIComponent(lessonId)}/whiteboard`,
    request,
  );
}
