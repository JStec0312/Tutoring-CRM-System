// @vitest-environment jsdom
import { useEffect } from 'react';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import type { ExcalidrawProps } from '@excalidraw/excalidraw/types';
import { ApiError } from '@/shared/api/api-error';
import { WhiteboardEditor } from '@/shared/whiteboard/components/whiteboard-editor';

const state = vi.hoisted(() => ({
  props: null as ExcalidrawProps | null,
  elements: [] as { id: string }[],
  mutateAsync: vi.fn(),
}));

vi.mock('@/shared/whiteboard/hooks/se-save-lesson-whiteboard', () => ({
  useSaveLessonWhiteboard: () => ({ mutateAsync: state.mutateAsync }),
}));

vi.mock('@/shared/whiteboard/realtime/merge-whiteboard-scenes', () => ({
  mergeWhiteboardScenes: (local: { elements: { id: string }[] }, remote: { elements: { id: string }[] }) => ({
    elements: [...new Map([...remote.elements, ...local.elements].map(element => [element.id, element])).values()],
    files: {},
  }),
}));

vi.mock('@excalidraw/excalidraw', () => ({
  CaptureUpdateAction: { NEVER: 'NEVER' },
  Excalidraw: (props: ExcalidrawProps) => {
    state.props = props;
    const { excalidrawAPI } = props;
    useEffect(() => {
      excalidrawAPI?.({
        getSceneElementsIncludingDeleted: () => state.elements,
        getFiles: () => ({}),
        addFiles: vi.fn(),
        updateScene: ({ elements }: { elements: { id: string }[] }) => { state.elements = elements; },
      } as unknown as Parameters<NonNullable<ExcalidrawProps['excalidrawAPI']>>[0]);
    }, [excalidrawAPI]);
    return <canvas data-testid="drawing" />;
  },
}));

beforeEach(() => {
  state.elements = [];
  state.mutateAsync.mockReset();
  state.mutateAsync.mockResolvedValue({ version: 4 });
});
afterEach(cleanup);

async function open(canEdit = true) {
  const result = render(<WhiteboardEditor lessonId="lesson-1"
    initialScene={{ elements: [], files: {} }} initialVersion={3} canEdit={canEdit} />);
  await screen.findByTestId('drawing');
  await act(async () => {});
  return result;
}

function pointerDown(tool = 'freedraw') {
  state.props!.onPointerDown!(
    { type: tool } as unknown as Parameters<NonNullable<ExcalidrawProps['onPointerDown']>>[0],
    {} as unknown as Parameters<NonNullable<ExcalidrawProps['onPointerDown']>>[1],
  );
}

function pointerUp() {
  state.props!.onPointerUp!(
    { type: 'freedraw' } as unknown as Parameters<NonNullable<ExcalidrawProps['onPointerUp']>>[0],
    {} as unknown as Parameters<NonNullable<ExcalidrawProps['onPointerUp']>>[1],
  );
}

async function stroke(id: string) {
  await act(async () => {
    pointerDown();
    pointerUp();
    // The library finalizes the scene after its pointer-up callback.
    state.elements = [...state.elements, { id }];
  });
}

it('saves the finalized stroke only after pointer release', async () => {
  await open();
  act(() => { pointerDown(); state.elements = [{ id: 'draft' }]; });
  expect(state.mutateAsync).not.toHaveBeenCalled();
  await act(async () => { pointerUp(); state.elements = [{ id: 'finished' }]; });
  expect(state.mutateAsync).toHaveBeenCalledWith({
    sceneJson: JSON.stringify({ elements: [{ id: 'finished' }], files: {} }),
    expectedVersion: 3,
  });
});

it('queues the latest completed scene using the acknowledged version', async () => {
  let finish!: (value: { version: number }) => void;
  state.mutateAsync.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
  await open();
  await stroke('first');
  await stroke('second');
  await stroke('third');
  expect(state.mutateAsync).toHaveBeenCalledTimes(1);
  act(() => { pointerDown(); state.elements = [...state.elements, { id: 'unfinished' }]; });
  await act(async () => { finish({ version: 4 }); });
  expect(state.mutateAsync).toHaveBeenCalledTimes(2);
  expect(state.mutateAsync.mock.calls[1][0]).toEqual({
    sceneJson: JSON.stringify({ elements: [{ id: 'first' }, { id: 'second' }, { id: 'third' }], files: {} }),
    expectedVersion: 4,
  });
});

it('does not save unchanged clicks or read-only drawings', async () => {
  const view = await open();
  await act(async () => { pointerDown(); pointerUp(); });
  expect(state.mutateAsync).not.toHaveBeenCalled();
  view.unmount();
  await open(false);
  await stroke('read-only');
  expect(state.mutateAsync).not.toHaveBeenCalled();
});

it('pauses autosave on failure and lets the user retry the current scene', async () => {
  state.mutateAsync.mockRejectedValueOnce(new Error('Offline'));
  await open();
  await stroke('first');
  await stroke('second');
  expect(state.mutateAsync).toHaveBeenCalledTimes(1);
  await act(async () => { fireEvent.click(screen.getByRole('button', { name: 'Save whiteboard' })); });
  expect(state.mutateAsync).toHaveBeenCalledTimes(2);
  expect(state.mutateAsync.mock.calls[1][0].expectedVersion).toBe(3);
});

it('discards queued work when the editor unmounts', async () => {
  let finish!: (value: { version: number }) => void;
  state.mutateAsync.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
  const view = await open();
  await stroke('first');
  await stroke('second');
  view.unmount();
  await act(async () => { finish({ version: 4 }); });
  expect(state.mutateAsync).toHaveBeenCalledTimes(1);
});

it('merges remote updates without saving them back and ignores older snapshots', async () => {
  const view = await open();
  state.elements = [{ id: 'local' }];
  view.rerender(<WhiteboardEditor lessonId="lesson-1" initialVersion={5} canEdit
    initialScene={{ elements: [{ id: 'remote' }] as never, files: {} }} />);
  expect(state.elements.map(element => element.id)).toEqual(['remote', 'local']);
  expect(state.mutateAsync).not.toHaveBeenCalled();
  view.rerender(<WhiteboardEditor lessonId="lesson-1" initialVersion={4} canEdit
    initialScene={{ elements: [{ id: 'stale' }] as never, files: {} }} />);
  expect(state.elements.map(element => element.id)).not.toContain('stale');
});

it('defers remote rendering while drawing and includes it in the completed save', async () => {
  const view = await open();
  act(() => { pointerDown(); state.elements = [{ id: 'local' }]; });
  view.rerender(<WhiteboardEditor lessonId="lesson-1" initialVersion={5} canEdit
    initialScene={{ elements: [{ id: 'remote' }] as never, files: {} }} />);
  expect(state.elements).toEqual([{ id: 'local' }]);
  await act(async () => { pointerUp(); });
  const request = state.mutateAsync.mock.calls[0][0];
  expect(request.expectedVersion).toBe(5);
  expect(JSON.parse(request.sceneJson).elements).toEqual([{ id: 'remote' }, { id: 'local' }]);
});

it('refreshes and retries a version conflict with merged completed strokes', async () => {
  state.mutateAsync.mockRejectedValueOnce(new ApiError(409, 'Lessons.WhiteboardVersionConflict'));
  const refreshScene = vi.fn().mockResolvedValue({
    version: 5, canEdit: true, scene: { elements: [{ id: 'remote' }], files: {} },
  });
  render(<WhiteboardEditor lessonId="lesson-1" initialScene={{ elements: [], files: {} }}
    initialVersion={3} canEdit refreshScene={refreshScene} />);
  await screen.findByTestId('drawing');
  await act(async () => {});
  await stroke('local');
  expect(refreshScene).toHaveBeenCalledTimes(1);
  expect(state.mutateAsync).toHaveBeenCalledTimes(2);
  expect(state.mutateAsync.mock.calls[1][0].expectedVersion).toBe(5);
  expect(JSON.parse(state.mutateAsync.mock.calls[1][0].sceneJson).elements)
    .toEqual([{ id: 'remote' }, { id: 'local' }]);
});

it('bounds conflict retries instead of looping forever', async () => {
  state.mutateAsync.mockRejectedValue(new ApiError(409, 'Lessons.WhiteboardVersionConflict'));
  const refreshScene = vi.fn().mockResolvedValue({
    version: 5, canEdit: true, scene: { elements: [], files: {} },
  });
  render(<WhiteboardEditor lessonId="lesson-1" initialScene={{ elements: [], files: {} }}
    initialVersion={3} canEdit refreshScene={refreshScene} />);
  await screen.findByTestId('drawing');
  await act(async () => {});
  await stroke('local');
  expect(state.mutateAsync).toHaveBeenCalledTimes(3);
  expect(refreshScene).toHaveBeenCalledTimes(2);
});


it('blocks removed tool shortcuts and canvas text editing without blocking inputs or copy', async () => {
  await open();
  const canvas = screen.getByTestId('drawing');
  for (const key of ['t', 'T', '8', 'k', 'K', 'Enter']) {
    expect(fireEvent.keyDown(canvas, { key })).toBe(false);
  }
  expect(fireEvent.keyDown(canvas, { key: 'v' })).toBe(true);
  expect(fireEvent.keyDown(canvas, { key: 't', ctrlKey: true })).toBe(true);
  expect(fireEvent.doubleClick(canvas)).toBe(false);

  const input = document.createElement('input');
  canvas.parentElement!.appendChild(input);
  expect(fireEvent.keyDown(input, { key: 't' })).toBe(true);
  expect(fireEvent.keyDown(input, { key: 'Enter' })).toBe(true);
});

it('rejects pasted text but allows drawings without text', async () => {
  await open();
  expect(await state.props!.onPaste!({ text: 'Not supported' }, null)).toBe(false);
  expect(await state.props!.onPaste!({ elements: [{ type: 'text' }] as never }, null)).toBe(false);
  expect(await state.props!.onPaste!({ elements: [{ type: 'freedraw' }] as never }, null)).toBe(true);
});


it('saves completed shape changes made with the selection tool', async () => {
  await open();
  await act(async () => {
    pointerDown('selection');
    state.elements = [{ id: 'moved-shape' }];
    pointerUp();
  });
  expect(state.mutateAsync).toHaveBeenCalledWith({
    sceneJson: JSON.stringify({ elements: [{ id: 'moved-shape' }], files: {} }),
    expectedVersion: 3,
  });
});
