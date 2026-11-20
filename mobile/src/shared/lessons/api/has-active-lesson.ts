import type { ApiClient } from '@/shared/api/api-client';

// The server owns lesson status, so the state survives app restarts and works on every device.
export async function hasActiveLesson(api: ApiClient, tutorOnly: boolean, signal: AbortSignal) {
  const response = await api.get<{ lesson: { lessonId: string } | null }>(`/api/lessons/current?tutorOnly=${tutorOnly}`, { signal });
  return response.lesson !== null;
}
