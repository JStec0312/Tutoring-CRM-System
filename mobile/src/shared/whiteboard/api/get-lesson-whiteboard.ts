import { WhiteboardScene } from "../types/whiteboard-scene";
import { LessonWhiteboardResponse } from "../types/lesson-whiteboard-response";
import { ApiClient } from "@/shared/api/api-client";
export function parseScene(sceneJson: string): WhiteboardScene {
  const scene: unknown = JSON.parse(sceneJson);

  if (
    typeof scene !== 'object' ||
    scene === null ||
    !('elements' in scene) ||
    !Array.isArray(scene.elements) ||
    !('files' in scene) ||
    typeof scene.files !== 'object' ||
    scene.files === null ||
    Array.isArray(scene.files)
  ) {
    throw new Error('The whiteboard scene has an invalid format.');
  }

  return scene as WhiteboardScene;
}

export async function getLessonWhiteboard(
  api: ApiClient,
  lessonId: string,
  signal: AbortSignal,
) {
  const response = await api.get<LessonWhiteboardResponse>(
    `/api/lessons/${encodeURIComponent(lessonId)}/whiteboard`,
    { signal },
  );

  return {
    ...response,
    scene: parseScene(response.sceneJson),
  };
}