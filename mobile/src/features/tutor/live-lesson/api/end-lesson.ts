import type { ApiClient } from '@/shared/api/api-client';

export function endLesson(api: ApiClient, lessonId: string) {
  return api.put(`/api/tutors/me/lessons/${encodeURIComponent(lessonId)}/status`, { status: 'Completed' });
}
