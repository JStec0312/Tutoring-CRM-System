export type LessonWhiteboardResponse = {
  lessonId: string;
  sceneJson: string;
  version: number;
  canEdit: boolean;
  updatedAtUtc: string | null;
};
