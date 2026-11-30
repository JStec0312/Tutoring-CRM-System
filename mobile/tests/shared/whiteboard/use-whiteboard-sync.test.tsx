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
