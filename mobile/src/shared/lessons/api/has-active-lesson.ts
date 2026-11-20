import type { ApiClient } from '@/shared/api/api-client';
import { getCurrentLesson } from './get-current-lesson';

export async function hasActiveLesson(api: ApiClient, tutorOnly: boolean, signal: AbortSignal) {
  return (await getCurrentLesson(api, tutorOnly, signal)) !== null;
}
