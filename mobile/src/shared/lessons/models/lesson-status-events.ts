const listeners = new Set<() => void>();

// Lets screens that change a lesson status ask the navigation to re-check, without polling.
export function notifyLessonStatusChanged() {
  listeners.forEach(listener => listener());
}

export function onLessonStatusChanged(listener: () => void) {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}
