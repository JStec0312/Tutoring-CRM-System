import { useCallback, useEffect, useState } from 'react';
import { AppState } from 'react-native';
import { useApi } from '@/shared/api/api-context';
import { hasActiveLesson } from '../api/has-active-lesson';
import { onLessonStatusChanged } from './lesson-status-events';

// Checked once on start, when the app returns to the foreground and after the user changes a lesson status.
export function useActiveLesson(tutorOnly: boolean) {
  // tutor only is a flag indicating whether to check for an active lesson for tutors or students.
  // it is used in the database queries (should we look by sttudentId or tutorId)
  const api = useApi();
  const [active, setActive] = useState(false);

  const refresh = useCallback((signal: AbortSignal) => {
    hasActiveLesson(api, tutorOnly, signal).then(result => {
      if (!signal.aborted) setActive(result);
    }).catch(() => {
      // Keep the last known state when the check fails; the indicator is informational.
    });
  }, [api, tutorOnly]);

  useEffect(() => {
    let controller = new AbortController();
    function check() {
      controller.abort();
      controller = new AbortController();
      refresh(controller.signal);
    }
    check();
    const appState = AppState.addEventListener('change', state => {
      if (state === 'active') check();
    });
    const unsubscribe = onLessonStatusChanged(check);
    return () => {
      controller.abort();
      appState.remove();
      unsubscribe();
    };
  }, [refresh]);

  return active;
}
