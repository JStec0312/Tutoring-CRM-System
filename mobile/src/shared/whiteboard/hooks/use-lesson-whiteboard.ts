import { useQuery } from '@tanstack/react-query';

import { useApi } from '@/shared/api/api-context';
import { useSessionManager } from '@/shared/session/AuthProvider';

import { getLessonWhiteboard } from '../api/get-lesson-whiteboard';

export function useLessonWhiteboard(lessonId: string) {
  const api = useApi();
  const session = useSessionManager();

  return useQuery({
    queryKey: [
      'lessons',
      'whiteboard',
      session.getGeneration(),
      lessonId,
    ],
    queryFn: ({ signal }) =>
      getLessonWhiteboard(api, lessonId, signal),
    retry: false,
    gcTime: 0,
  });
}