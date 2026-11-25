import { useCurrentLesson } from './use-current-lesson';

export function useActiveLesson(tutorOnly: boolean) {
  const query = useCurrentLesson(tutorOnly);
  return Boolean(query.data);
}
