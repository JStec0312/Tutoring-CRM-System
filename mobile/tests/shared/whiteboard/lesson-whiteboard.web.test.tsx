// @vitest-environment jsdom
import { useEffect } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeAll, expect, it, vi } from 'vitest';
import { ApiProvider } from '@/shared/api/api-context';
import type { ApiClient } from '@/shared/api/api-client';
import { LessonWhiteboard } from '@/shared/whiteboard/components/lesson-whiteboard.web';

vi.mock('react-native', () => vi.importActual('react-native-web'));

const { editorMounted } = vi.hoisted(() => ({ editorMounted: vi.fn() }));

vi.mock('@/shared/session/AuthProvider', () => ({
  useSessionManager: () => ({ getGeneration: () => 0 }),
}));

vi.mock('@/shared/whiteboard/realtime/use-whiteboard-sync', () => ({
  useLessonWhiteboardSync: () => ({
    connectionStatus: 'connected',
    reconnect: vi.fn(),
  }),
}));

vi.mock('@excalidraw/excalidraw', () => ({
  Excalidraw: ({ initialData, viewModeEnabled }: {
    initialData: { elements: { text: string }[] };
    viewModeEnabled: boolean;
  }) => {
    useEffect(() => { editorMounted(); }, []);
    return <div data-testid="editor" data-read-only={String(viewModeEnabled)}>
      {initialData.elements.map((element, index) => <p key={index}>{element.text}</p>)}
    </div>;
  },
}));

beforeAll(() => {
  // jsdom does not implement the native dialog methods used by the browser.
  HTMLDialogElement.prototype.showModal = function () {
    this.setAttribute('open', '');
  };
  HTMLDialogElement.prototype.close = function () {
    this.removeAttribute('open');
  };
});

afterEach(() => { cleanup(); vi.clearAllMocks(); });

it('loads the saved scene on opening, applies read-only mode and preserves the editor when minimized', async () => {
  const get = vi.fn().mockResolvedValue({
    lessonId: 'lesson-1',
    sceneJson: JSON.stringify({ elements: [{ text: 'Saved lesson work' }], files: {} }),
    version: 3,
    canEdit: false,
    updatedAtUtc: '2026-11-27T12:00:00Z',
  });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: 0 } } });
  render(<QueryClientProvider client={client}>
    <ApiProvider client={{ get } as unknown as ApiClient}>
      <LessonWhiteboard lessonId="lesson-1" />
    </ApiProvider>
  </QueryClientProvider>);

  expect(get).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole('button', { name: 'Open whiteboard' }));
  await screen.findByText('Saved lesson work');
  await waitFor(() => expect(editorMounted).toHaveBeenCalledOnce());
  expect(screen.getByText('Connected to the whiteboard.')).toBeTruthy();
  expect(get).toHaveBeenCalledWith('/api/lessons/lesson-1/whiteboard', {
    signal: expect.any(AbortSignal),
  });
  expect(screen.getByTestId('editor').getAttribute('data-read-only')).toBe('true');

  const dialog = screen.getByRole('dialog') as HTMLDialogElement;
  act(() => { dialog.close(); });
  fireEvent.click(screen.getByRole('button', { name: 'Return to whiteboard' }));

  expect(dialog.open).toBe(true);
  expect(screen.getByText('Saved lesson work')).toBeTruthy();
  expect(editorMounted).toHaveBeenCalledTimes(1);
  expect(get).toHaveBeenCalledTimes(1);
});
