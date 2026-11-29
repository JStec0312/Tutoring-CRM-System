import { useMutation, useQueryClient } from '@tanstack/react-query';

import { useApi } from '@/shared/api/api-context';
import { ApiError } from '@/shared/api/api-error';
import { useSessionManager } from '@/shared/session/AuthProvider';
import { SaveLessonWhiteboardRequest } from '../types/save-lesson-whiteboard-request';
import { saveLessonWhiteboard } from '../api/save-lesson-whiteboard';



export function useSaveLessonWhiteboard(lessonId: string) {
  const api = useApi();
  const session = useSessionManager();
  const queryClient = useQueryClient();
  const generation = session.getGeneration();

  function refreshWhiteboard() {
    if (session.getGeneration() !== generation) {
      return;
    }

    void queryClient.invalidateQueries({
      queryKey: ['lessons', 'whiteboard', generation, lessonId],
      exact: true,
    });
  }

  return useMutation({
    mutationFn: (request: SaveLessonWhiteboardRequest) =>
      saveLessonWhiteboard(api, lessonId, request),

    onSuccess: () => {
      refreshWhiteboard();
    },

    onError: (error) => {
      if (
        error instanceof ApiError &&
        (
          error.status === 409 ||
          error.code === 'Lessons.WhiteboardReadOnly'
        )
      ) {
        refreshWhiteboard();
      }
    },

    retry: false,
    gcTime: 0,
  });
}