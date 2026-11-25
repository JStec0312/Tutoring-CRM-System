import { useEffect } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useApi } from '@/shared/api/api-context';
import { useSessionManager } from '@/shared/session/AuthProvider';
import { getCurrentLesson } from '../api/get-current-lesson';
import { onLessonStatusChanged } from './lesson-status-events';

export function useCurrentLesson(tutorOnly: boolean) {
  const api = useApi();
  const session = useSessionManager();
  const queryClient = useQueryClient();
  const query = useQuery({
    queryKey: ['lessons', 'current', session.getGeneration(), tutorOnly],
    queryFn: ({ signal }) => getCurrentLesson(api, tutorOnly, signal),
    refetchInterval: 10_000,
    retry: false,
  });

  useEffect(() => onLessonStatusChanged(() => {
    void queryClient.invalidateQueries(
      { queryKey: ['lessons', 'current'] },
      { cancelRefetch: false },
    );
  }), [queryClient]);

  return query;
}
