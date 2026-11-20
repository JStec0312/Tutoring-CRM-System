import type { ApiClient } from '@/shared/api/api-client';

export type CurrentLesson = {
  lessonId: string;
  tutoringAgreementId: string;
  subject: string;
  startsAtUtc: string;
  endsAtUtc: string;
  studentDisplayName: string;
  tutorFirstName: string | null;
  tutorLastName: string | null;
};

// The server owns lesson status, so the state survives app restarts and works on every device.
export async function getCurrentLesson(api: ApiClient, tutorOnly: boolean, signal: AbortSignal) {
  const response = await api.get<{ lesson: CurrentLesson | null }>(`/api/lessons/current?tutorOnly=${tutorOnly}`, { signal });
  return response.lesson;
}
