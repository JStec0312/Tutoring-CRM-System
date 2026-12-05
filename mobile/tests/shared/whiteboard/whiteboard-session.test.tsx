// @vitest-environment jsdom
import { act, cleanup, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, expect, it, vi } from 'vitest';
import { ApiProvider } from '@/shared/api/api-context';
import type { ApiClient } from '@/shared/api/api-client';
import { ApiError } from '@/shared/api/api-error';
import { WhiteboardSession } from '@/shared/whiteboard/components/whiteboard-session';
import type { WhiteboardEditorProps } from '@/shared/whiteboard/types/whiteboard-editor-props';

const state = vi.hoisted(() => ({ props: null as WhiteboardEditorProps | null }));
vi.mock('react-native', () => vi.importActual('react-native-web'));
vi.mock('@/shared/session/AuthProvider', () => ({ useSessionManager: () => ({ getGeneration: () => 1 }) }));
vi.mock('@/shared/whiteboard/realtime/use-whiteboard-sync', () => ({
  useLessonWhiteboardSync: () => ({
    connectionStatus: 'connected', reconnect: vi.fn(),
    collaborators: new Map([['participant-1', { pointer: { x: 10, y: 20, tool: 'pointer' } }]]),
    moveCursor: vi.fn(), hideCursor: vi.fn(), latestUpdate: null,
  }),
}));
vi.mock('@/shared/whiteboard/components/whiteboard-editor', () => ({
  WhiteboardEditor: (props: WhiteboardEditorProps) => {
    state.props = props;
    return <div>Shared editor</div>;
  },
}));
afterEach(cleanup);

it('loads the authorized scene and sends only scene data and operations to the editor', async () => {
  const get = vi.fn().mockResolvedValue({
    lessonId: 'lesson-1', sceneJson: '{"elements":[],"files":{}}', version: 7, canEdit: true,
  });
  const put = vi.fn().mockResolvedValue({ lessonId: 'lesson-1', version: 8, updatedAtUtc: '2026-12-05T12:00:00Z' });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}>
    <ApiProvider client={{ get, put } as unknown as ApiClient}><WhiteboardSession lessonId="lesson-1" /></ApiProvider>
  </QueryClientProvider>);
  await screen.findByText('Shared editor');
  expect(state.props!.initialVersion).toBe(7);
  expect(JSON.parse(JSON.stringify(state.props!.collaborators))).toEqual([
    ['participant-1', { pointer: { x: 10, y: 20, tool: 'pointer' } }],
  ]);
  expect(JSON.stringify(state.props)).not.toContain('accessToken');
  const request = { sceneJson: '{"elements":[],"files":{}}', expectedVersion: 7 };
  let result;
  await act(async () => { result = await state.props!.saveScene(request); });
  expect(put).toHaveBeenCalledWith('/api/lessons/lesson-1/whiteboard', request);
  expect(result).toEqual({ success: true, response: expect.objectContaining({ version: 8 }) });
  await waitFor(() => expect(state.props!.initialVersion).toBe(8));
  expect(get).toHaveBeenCalledOnce();
  put.mockRejectedValueOnce(new ApiError(409, 'Lessons.WhiteboardVersionConflict'));
  await act(async () => { result = await state.props!.saveScene(request); });
  expect(JSON.parse(JSON.stringify(result))).toEqual({ success: false, status: 409, code: 'Lessons.WhiteboardVersionConflict' });
  await waitFor(() => expect(get).toHaveBeenCalledTimes(2));
});
