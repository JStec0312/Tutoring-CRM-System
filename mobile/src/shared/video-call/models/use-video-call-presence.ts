import { useQuery } from '@tanstack/react-query';
import { useApi } from '@/shared/api/api-context';
import { useSessionManager } from '@/shared/session/AuthProvider';
import { getVideoCallPresence } from '../api/get-video-call-presence';

export function useVideoCallPresence(lessonId: string) {
  const api = useApi();
  const session = useSessionManager();
  return useQuery({
    queryKey: ['lessons', 'video-call-presence', session.getGeneration(), lessonId],
    queryFn: ({ signal }) => getVideoCallPresence(api, lessonId, signal),
    refetchInterval: 5_000,
    retry: false,
    gcTime: 0,
  });
}
