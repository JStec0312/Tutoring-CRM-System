// @vitest-environment jsdom
import { StudentLiveLessonScreen } from '@/features/student/live-lesson/components/live-lesson-screen';
import { useEffect, useState } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { ApiProvider } from '@/shared/api/api-context';
import type { ApiClient } from '@/shared/api/api-client';
import { ApiError } from '@/shared/api/api-error';

vi.mock('react-native', () => vi.importActual('react-native-web'));
vi.mock('expo-router', () => ({ useRouter: () => ({ navigate: vi.fn() }) }));
vi.mock('react-native-safe-area-context', async () => {
  const { View } = await vi.importActual<typeof import('react-native')>('react-native-web');
  return { SafeAreaView: View };
});
vi.mock('@/shared/session/AuthProvider', () => ({ useSessionManager: () => ({ getGeneration: () => 0 }) }));
vi.mock('@/shared/video-call/components/lesson-video-call', () => ({
  LessonVideoCall: ({ lessonId }: { lessonId: string }) => {
    const [connected, setConnected] = useState(false);
    useEffect(() => () => disconnected(), []);
    return <button onClick={() => setConnected(true)}>{connected ? `Connected ${lessonId}` : 'Join call'}</button>;
  },
}));
const { disconnected } = vi.hoisted(() => ({ disconnected: vi.fn() }));


const lesson = {
  lessonId: 'lesson-1', tutoringAgreementId: 'agreement-1', subject: 'English',
  studentDisplayName: 'Anna Nowak', tutorFirstName: 'Maria', tutorLastName: 'Kowalska',
  startsAtUtc: '2026-11-25T16:00:00Z', endsAtUtc: '2026-11-25T17:00:00Z',
};

afterEach(() => { cleanup(); vi.clearAllMocks(); });

function setup(get: ReturnType<typeof vi.fn>) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: 0 } } });
  render(<QueryClientProvider client={queryClient}>
    <ApiProvider client={{ get } as unknown as ApiClient}><StudentLiveLessonScreen /></ApiProvider>
  </QueryClientProvider>);
  return queryClient;
}

it('loads the student active lesson and offers the shared call without tutor actions', async () => {
  const get = vi.fn().mockResolvedValue({ lesson });
  setup(get);
  await screen.findByRole('button', { name: 'Join call' });
  expect(get).toHaveBeenCalledWith('/api/lessons/current?tutorOnly=false', expect.objectContaining({ signal: expect.any(AbortSignal) }));
  expect(screen.getByText('English')).toBeTruthy();
  expect(screen.queryByRole('button', { name: 'End lesson' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Start a lesson' })).toBeNull();
});

it('keeps the call mounted and connected while switching sections', async () => {
  setup(vi.fn().mockResolvedValue({ lesson }));
  fireEvent.click(await screen.findByRole('button', { name: 'Join call' }));
  await screen.findByRole('button', { name: 'Connected lesson-1' });
  fireEvent.click(screen.getByRole('button', { name: 'Whiteboard' }));
  expect(screen.queryByRole('button', { name: 'Connected lesson-1' })).toBeNull();
  expect(disconnected).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole('button', { name: 'Materials' }));
  fireEvent.click(screen.getByRole('button', { name: 'Video' }));
  expect(screen.getByRole('button', { name: 'Connected lesson-1' })).toBeTruthy();
  expect(disconnected).not.toHaveBeenCalled();
});

it('shows a waiting state and can discover a lesson started by the tutor', async () => {
  const get = vi.fn().mockResolvedValueOnce({ lesson: null }).mockResolvedValue({ lesson });
  setup(get);
  fireEvent.click(await screen.findByRole('button', { name: 'Refresh' }));
  await screen.findByRole('button', { name: 'Join call' });
});

it('unmounts the call when the refreshed server response reports that the lesson ended', async () => {
  const get = vi.fn().mockResolvedValue({ lesson });
  const client = setup(get);
  await screen.findByRole('button', { name: 'Join call' });
  get.mockResolvedValue({ lesson: null });
  await act(async () => { await client.invalidateQueries({ queryKey: ['lessons', 'current'] }); });
  await screen.findByRole('button', { name: 'Refresh' });
  expect(disconnected).toHaveBeenCalledTimes(1);
});

it('reports a failed read and supports retry', async () => {
  const get = vi.fn().mockRejectedValueOnce(new ApiError(503, 'Network.Unavailable')).mockResolvedValue({ lesson });
  setup(get);
  fireEvent.click(await screen.findByRole('button', { name: 'Try again' }));
  await screen.findByRole('button', { name: 'Join call' });
  await waitFor(() => expect(get).toHaveBeenCalledTimes(2));
});
