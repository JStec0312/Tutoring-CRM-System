// @vitest-environment jsdom
import { useState } from 'react';
import { QueryClient, QueryClientProvider, focusManager } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { ApiProvider } from '@/shared/api/api-context';
import type { ApiClient } from '@/shared/api/api-client';
import { LessonVideoCall } from '@/shared/video-call/components/lesson-video-call';

vi.mock('react-native', () => vi.importActual('react-native-web'));

// This suite exercises presence; native session lifecycle has separate tests.
vi.mock('@/shared/video-call/providers/video-call-provider', () => ({
  useVideoCall: () => {
    const [room, setRoom] = useState<object | null>(null);
    let lessonId: string | null = null;
    if (room) lessonId = 'lesson-1';
    return {
      room, lessonId, isConnecting: false,
      joinCall: async () => { setRoom({}); },
      leaveCall: async () => { setRoom(null); },
    };
  },
}));

vi.mock('@/shared/session/AuthProvider', () => ({ useSessionManager: () => ({ getGeneration: () => 0 }) }));
vi.mock('@/shared/video-call/components/video-call-room', () => ({
  VideoCallRoom: ({ onLeave }: { onLeave: () => void }) => <button onClick={onLeave}>Leave test call</button>,
}));

afterEach(() => { cleanup(); focusManager.setFocused(undefined); vi.clearAllMocks(); });

function setup(get: ReturnType<typeof vi.fn>) {
  focusManager.setFocused(true);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: 0 } } });
  const post = vi.fn().mockResolvedValue({ serverUrl: 'wss://livekit.test', accessToken: 'test-token' });
  render(<QueryClientProvider client={client}><ApiProvider client={{ get, post } as unknown as ApiClient}>
    <LessonVideoCall lessonId="lesson-1" />
  </ApiProvider></QueryClientProvider>);
  return { client, post };
}

it('shows the room presence without joining or requesting media', async () => {
  const get = vi.fn().mockResolvedValue({ isSomeoneWaiting: true });
  const { post } = setup(get);
  await screen.findByText('The other participant is already in the call and waiting for you.');
  expect(get).toHaveBeenCalledWith('/api/lessons/lesson-1/video-call/presence', expect.objectContaining({ signal: expect.any(AbortSignal) }));
  expect(post).not.toHaveBeenCalled();
});

it('updates the waiting message when the next response reports an empty room', async () => {
  const get = vi.fn().mockResolvedValue({ isSomeoneWaiting: true });
  const { client } = setup(get);
  await screen.findByText('The other participant is already in the call and waiting for you.');
  get.mockResolvedValue({ isSomeoneWaiting: false });
  await act(async () => { await client.invalidateQueries({ queryKey: ['lessons', 'video-call-presence'] }); });
  await screen.findByText('No one else has joined the call yet.');
});

it('does not misreport an unavailable presence service as an empty room', async () => {
  const get = vi.fn().mockRejectedValue(new Error('LiveKit unavailable'));
  setup(get);
  await screen.findByText('Could not check whether someone is waiting. You can still join the call.');
  expect(screen.queryByText('No one else has joined the call yet.')).toBeNull();
  expect(screen.getByRole('button', { name: 'Join call' }).getAttribute('aria-disabled')).not.toBe('true');
});

it('stops checking while in the call and reads fresh presence after leaving', async () => {
  const get = vi.fn().mockResolvedValue({ isSomeoneWaiting: false });
  const { client } = setup(get);
  await screen.findByText('No one else has joined the call yet.');
  fireEvent.click(screen.getByRole('button', { name: 'Join call' }));
  await screen.findByRole('button', { name: 'Leave test call' });
  await waitFor(() => expect(client.getQueryCache().findAll({ queryKey: ['lessons', 'video-call-presence'] })).toHaveLength(0));
  get.mockResolvedValue({ isSomeoneWaiting: true });
  fireEvent.click(screen.getByRole('button', { name: 'Leave test call' }));
  await screen.findByText('The other participant is already in the call and waiting for you.');
  expect(get).toHaveBeenCalledTimes(2);
});

it('automatically discovers someone entering the call at the next poll', async () => {
  const get = vi.fn().mockResolvedValueOnce({ isSomeoneWaiting: false }).mockResolvedValue({ isSomeoneWaiting: true });
  setup(get);
  await screen.findByText('No one else has joined the call yet.');
  await screen.findByText('The other participant is already in the call and waiting for you.', {}, { timeout: 7_000 });
  expect(get.mock.calls.length).toBeGreaterThanOrEqual(2);
}, 10_000);
