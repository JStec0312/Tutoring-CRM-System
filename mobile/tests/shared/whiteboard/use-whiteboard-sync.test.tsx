// @vitest-environment jsdom
import { act, cleanup, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { useLessonWhiteboardSync } from '@/shared/whiteboard/realtime/use-whiteboard-sync';

const state = vi.hoisted(() => ({
  session: { getGeneration: () => 1 },
  queryClient: { invalidateQueries: vi.fn().mockResolvedValue(undefined) },
  connection: {
    start: vi.fn().mockResolvedValue(undefined),
    stop: vi.fn().mockResolvedValue(undefined),
    send: vi.fn().mockResolvedValue(undefined),
    invoke: vi.fn().mockResolvedValue(undefined),
    on: vi.fn(), onreconnecting: vi.fn(), onreconnected: vi.fn(), onclose: vi.fn(),
  },
}));
vi.mock('@/shared/session/AuthProvider', () => ({
  useSessionManager: () => state.session,
  useAuth: () => ({ isAuthenticated: true }),
}));
vi.mock('@tanstack/react-query', () => ({ useQueryClient: () => state.queryClient }));
vi.mock('@/shared/whiteboard/realtime/create-whieboard-connection', () => ({
  createWhiteboardConnection: () => state.connection,
}));

beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

function update(version: number, lessonId = 'lesson-1') {
  return { lessonId, version, sceneJson: '{"elements":[],"files":{}}', updatedAtUtc: null };
}

it('subscribes before connecting and refreshes after each join', async () => {
  const { result } = renderHook(() => useLessonWhiteboardSync('lesson-1'));
  await act(async () => {});
  expect(state.connection.on.mock.invocationCallOrder[0]).toBeLessThan(state.connection.start.mock.invocationCallOrder[0]);
  expect(state.connection.invoke).toHaveBeenCalledWith('JoinLesson', 'lesson-1');
  expect(state.queryClient.invalidateQueries).toHaveBeenCalledWith({
    queryKey: ['lessons', 'whiteboard', 1, 'lesson-1'], exact: true,
  });
  expect(result.current.connectionStatus).toBe('connected');
  await act(async () => { state.connection.onreconnected.mock.calls[0][0](); });
  expect(state.queryClient.invalidateQueries).toHaveBeenCalledTimes(2);
});

it('ignores duplicate, older and other-lesson events', async () => {
  const { result } = renderHook(() => useLessonWhiteboardSync('lesson-1'));
  await act(async () => {});
  const receive = state.connection.on.mock.calls[0][1];
  act(() => { receive(update(5)); receive(update(4)); receive(update(5)); receive(update(9, 'other')); });
  expect(result.current.latestUpdate?.version).toBe(5);
  expect(result.current.latestUpdate?.scene).toEqual({ elements: [], files: {} });
});

it('stops the connection and ignores callbacks after unmount', async () => {
  const { result, unmount } = renderHook(() => useLessonWhiteboardSync('lesson-1'));
  await act(async () => {});
  const receive = state.connection.on.mock.calls[0][1];
  unmount();
  act(() => { receive(update(5)); });
  expect(result.current.latestUpdate).toBeNull();
  expect(state.connection.stop).toHaveBeenCalledTimes(1);
});

it('sends the latest scene position, cancels pending moves on hide and clears peers on reconnect', async () => {
  vi.stubEnv('EXPO_PUBLIC_WHITEBOARD_CURSOR_INTERVAL_MS', '750');
  vi.useFakeTimers();
  try {
    const { result } = renderHook(() => useLessonWhiteboardSync('lesson-1'));
    await act(async () => {});
    result.current.moveCursor(1, 2);
    result.current.moveCursor(-8, 0);
    vi.advanceTimersByTime(749);
    expect(state.connection.send).not.toHaveBeenCalled();
    vi.advanceTimersByTime(1);
    expect(state.connection.send.mock.calls).toEqual([['MoveCursor', -8, 0]]);
    result.current.moveCursor(3, 4);
    result.current.hideCursor();
    vi.advanceTimersByTime(750);
    expect(state.connection.send.mock.calls[1]).toEqual(['HideCursor']);
    expect(state.connection.send).toHaveBeenCalledTimes(2);

    const events = new Map(state.connection.on.mock.calls.map(([name, handler]) => [name, handler]));
    act(() => events.get('CursorMoved')({ participantId: 'peer', x: -3, y: 6 }));
    expect([...result.current.collaborators.values()][0].pointer).toEqual({ x: -3, y: 6, tool: 'pointer' });
    act(() => events.get('CursorHidden')('peer'));
    expect(result.current.collaborators.size).toBe(0);
    act(() => events.get('CursorMoved')({ participantId: 'peer', x: 1, y: 1 }));
    act(() => state.connection.onreconnecting.mock.calls[0][0]());
    expect(result.current.collaborators.size).toBe(0);
  } finally {
    vi.unstubAllEnvs();
    vi.useRealTimers();
  }
});
