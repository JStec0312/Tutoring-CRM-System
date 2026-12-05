// @vitest-environment jsdom
import { useEffect } from 'react';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { WhiteboardEditor } from '@/shared/whiteboard/components/whiteboard-editor.native';
import type { WhiteboardEditorProps } from '@/shared/whiteboard/types/whiteboard-editor-props';

type SurfaceProps = WhiteboardEditorProps & { dom: { onRenderProcessGone: () => void; scrollEnabled: boolean } };
const state = vi.hoisted(() => ({ props: null as SurfaceProps | null, mounts: vi.fn() }));
vi.mock('react-native', () => vi.importActual('react-native-web'));
vi.mock('@/shared/whiteboard/components/whiteboard-surface.dom', () => ({
  default: function WhiteboardSurfaceMock(props: SurfaceProps) {
    state.props = props;
    useEffect(() => { state.mounts(); }, []);
    return <div>DOM surface</div>;
  },
}));

beforeEach(() => vi.clearAllMocks());
afterEach(() => { cleanup(); vi.useRealTimers(); });

function show() {
  const props: WhiteboardEditorProps = {
    lessonId: 'lesson-1', initialScene: { elements: [], files: {} }, initialVersion: 1,
    canEdit: true, saveScene: vi.fn(), onDirtyChange: vi.fn().mockResolvedValue(undefined),
  };
  return { props, view: render(<WhiteboardEditor {...props} />) };
}

it('keeps the WebView mounted when a newer scene or read-only permission arrives', async () => {
  const { props, view } = show();
  expect(state.props!.dom.scrollEnabled).toBe(false);
  expect(screen.getByText('Loading editor…')).toBeTruthy();
  await act(async () => { await state.props!.onReady!(); });
  expect(screen.queryByText('Loading editor…')).toBeNull();
  view.rerender(<WhiteboardEditor {...props} initialVersion={2} canEdit={false} />);
  expect(state.mounts).toHaveBeenCalledOnce();
  expect(state.props!.initialVersion).toBe(2);
  expect(state.props!.canEdit).toBe(false);
  expect(state.props!.saveScene).toBe(props.saveScene);
});

it('reports a process crash and reloads only when requested', async () => {
  show();
  await act(async () => { await state.props!.onReady!(); });
  act(() => { state.props!.dom.onRenderProcessGone(); });
  expect(screen.getByRole('alert').textContent).toContain('unsaved changes may be lost');
  expect(state.mounts).toHaveBeenCalledOnce();
  fireEvent.click(screen.getByRole('button', { name: 'Reload saved whiteboard' }));
  expect(state.mounts).toHaveBeenCalledTimes(2);
});

it('offers retry when the editor never becomes ready', () => {
  vi.useFakeTimers();
  show();
  act(() => vi.advanceTimersByTime(30_000));
  expect(screen.getByRole('button', { name: 'Reload saved whiteboard' })).toBeTruthy();
});
