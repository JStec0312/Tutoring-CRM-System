// @vitest-environment jsdom
import { useEffect } from 'react';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import type { ApiClient } from '@/shared/api/api-client';
import { ApiProvider } from '@/shared/api/api-context';

vi.mock('react-native', () => vi.importActual('react-native-web'));
vi.mock('react-native-safe-area-context', async () => {
  const { View } = await vi.importActual<typeof import('react-native')>('react-native-web');
  return { SafeAreaView: View };
});
vi.mock('expo-router', () => ({
  useRouter: () => ({ push: vi.fn(), navigate: vi.fn() }),
  useFocusEffect: (effect: Parameters<typeof useEffect>[0]) => useEffect(effect, [effect]),
}));

import { TutorLiveLessonScreen } from '@/features/tutor/live-lesson/components/live-lesson-screen';

beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

function renderScreen(get: ApiClient['get']) {
  const api = { get } as unknown as ApiClient;
  return render(<ApiProvider client={api}><TutorLiveLessonScreen /></ApiProvider>);
}

it('shows the active lesson room, with no functionality yet, when a lesson is in progress', async () => {
  const get = vi.fn(async (path: string) => path.startsWith('/api/lessons/current')
    ? { lesson: { lessonId: 'lesson-1' } }
    : []);
  renderScreen(get as ApiClient['get']);
  await screen.findByText('ACTIVE');
  expect(screen.queryByText('No upcoming lessons.')).toBeNull();
  expect(screen.getByRole('button', { name: 'End lesson' }).getAttribute('aria-disabled')).toBe('true');
});

it('keeps showing the next-lessons list when no lesson is active', async () => {
  const get = vi.fn(async (path: string) => path.startsWith('/api/lessons/current')
    ? { lesson: null }
    : []);
  renderScreen(get as ApiClient['get']);
  await screen.findByText('No upcoming lessons.');
  expect(screen.queryByText('ACTIVE')).toBeNull();
});
