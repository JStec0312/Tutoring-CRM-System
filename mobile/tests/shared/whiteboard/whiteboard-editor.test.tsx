// @vitest-environment jsdom
import { useEffect } from 'react';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import type { ExcalidrawProps } from '@excalidraw/excalidraw/types';
import { WhiteboardEditor } from '@/shared/whiteboard/components/whiteboard-editor';

const state = vi.hoisted(() => ({
  props: null as ExcalidrawProps | null,
  elements: [] as { id: string }[],
  mutateAsync: vi.fn(),
}));

vi.mock('@/shared/whiteboard/hooks/se-save-lesson-whiteboard', () => ({
  useSaveLessonWhiteboard: () => ({ mutateAsync: state.mutateAsync }),
}));

vi.mock('@excalidraw/excalidraw', () => ({
  Excalidraw: (props: ExcalidrawProps) => {
    state.props = props;
    const { excalidrawAPI } = props;
    useEffect(() => {
      excalidrawAPI?.({
        getSceneElementsIncludingDeleted: () => state.elements,
        getFiles: () => ({}),
      } as unknown as Parameters<NonNullable<ExcalidrawProps['excalidrawAPI']>>[0]);
    }, [excalidrawAPI]);
    return <div data-testid="drawing" />;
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

it('does not save unchanged clicks, other tools or read-only drawings', async () => {
  const view = await open();
  await act(async () => { pointerDown(); pointerUp(); });
  await act(async () => { pointerDown('selection'); state.elements = [{ id: 'selection' }]; pointerUp(); });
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
