import type { ApiClient } from '@/shared/api/api-client';

export type VideoCallPresence = { isSomeoneWaiting: boolean };

export function getVideoCallPresence(api: ApiClient, lessonId: string, signal: AbortSignal) {
  return api.get<VideoCallPresence>(`/api/lessons/${encodeURIComponent(lessonId)}/video-call/presence`, { signal });
}
