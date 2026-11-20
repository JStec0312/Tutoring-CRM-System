import type { ApiClient } from '@/shared/api/api-client';

export function startLesson(api: ApiClient, lessonId: string) {
  return api.put(`/api/tutors/me/lessons/${encodeURIComponent(lessonId)}/status`, { status: 'InProgress' });
}
