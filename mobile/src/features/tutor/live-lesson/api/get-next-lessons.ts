import type { ApiClient } from '@/shared/api/api-client';

export type NextLesson = {
  lessonId: string;
  studentDisplayName: string;
  subject: string;
  startsAtUtc: string;
  endsAtUtc: string;
  status: string;
};

const LESSON_LIMIT = 5;
const SEARCH_DAYS = 60;

export async function getNextLessons(api: ApiClient, signal: AbortSignal) {
  const from = new Date();
  const to = new Date(from.getTime() + SEARCH_DAYS * 24 * 60 * 60 * 1000);
  const query = new URLSearchParams({ from: from.toISOString(), to: to.toISOString(), tutorOnly: 'true' });
  const lessons = await api.get<NextLesson[]>(`/api/calendar?${query}`, { signal });
  return lessons
    .filter(lesson => lesson.status === 'Scheduled')
    .sort((a, b) => Date.parse(a.startsAtUtc) - Date.parse(b.startsAtUtc))
    .slice(0, LESSON_LIMIT);
}
