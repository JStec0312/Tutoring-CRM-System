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
  updateScene: vi.fn(),
}));

async function saveScene(request: import('@/shared/whiteboard/types/save-lesson-whiteboard-request').SaveLessonWhiteboardRequest): Promise<import('@/shared/whiteboard/types/whiteboard-save-result').WhiteboardSaveResult> {
  try {
    return { success: true, response: await state.mutateAsync(request) };
  } catch (error) {
    if (error instanceof ApiError) return { success: false, status: error.status, code: error.code };
    return { success: false, status: 0, code: 'Whiteboard.SaveFailed' };
  }
}

vi.mock('@/shared/whiteboard/realtime/merge-whiteboard-scenes', () => ({
  mergeWhiteboardScenes: (local: { elements: { id: string }[] }, remote: { elements: { id: string }[] }) => ({
    elements: [...new Map([...remote.elements, ...local.elements].map(element => [element.id, element])).values()],
    files: {},
  }),
}));

vi.mock('@excalidraw/excalidraw', () => ({
  CaptureUpdateAction: { NEVER: 'NEVER' },
  hashElementsVersion: (elements: { id: string }[]) => {
    let hash = 0;
    for (const element of elements) {
      for (const character of element.id) hash = hash * 31 + character.charCodeAt(0);
    }
    return hash;
  },
  Excalidraw: (props: ExcalidrawProps) => {
    state.props = props;
    const { excalidrawAPI } = props;
    useEffect(() => {
      excalidrawAPI?.({
        getSceneElementsIncludingDeleted: () => state.elements,
        getFiles: () => ({}),
        addFiles: vi.fn(),
        updateScene: state.updateScene,
      } as unknown as Parameters<NonNullable<ExcalidrawProps['excalidrawAPI']>>[0]);
    }, [excalidrawAPI]);
    return <canvas data-testid="drawing" />;
  },
}));

beforeEach(() => {
  state.elements = [];
  state.updateScene.mockReset();
  state.updateScene.mockImplementation(({ elements }: { elements?: { id: string }[] }) => {
    if (elements) state.elements = elements;
  });
  state.mutateAsync.mockReset();
  state.mutateAsync.mockResolvedValue({ version: 4 });
});
afterEach(cleanup);

async function open(canEdit = true) {
  const result = render(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1"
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

function nativePointerEvent(type: string, pointerId: number) {
  const event = new Event(type, { bubbles: true });
  Object.defineProperty(event, 'pointerId', { value: pointerId });
  return event;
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
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={5} canEdit
    initialScene={{ elements: [{ id: 'remote' }] as never, files: {} }} />);
  expect(state.elements.map(element => element.id)).toEqual(['remote', 'local']);
  expect(state.mutateAsync).not.toHaveBeenCalled();
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={4} canEdit
    initialScene={{ elements: [{ id: 'stale' }] as never, files: {} }} />);
  expect(state.elements.map(element => element.id)).not.toContain('stale');
});

it('defers remote rendering while drawing and includes it in the completed save', async () => {
  const view = await open();
  act(() => { pointerDown(); state.elements = [{ id: 'local' }]; });
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={5} canEdit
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
  render(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialScene={{ elements: [], files: {} }}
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
  render(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialScene={{ elements: [], files: {} }}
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


it('finishes a cancelled gesture and accepts later remote updates', async () => {
  const view = await open();
  await act(async () => {
    fireEvent(screen.getByTestId('drawing'), nativePointerEvent('pointerdown', 1));
    pointerDown();
    state.elements = [{ id: 'cancelled-stroke' }];
    fireEvent(screen.getByTestId('drawing'), nativePointerEvent('pointercancel', 1));
  });
  expect(state.mutateAsync).toHaveBeenCalledOnce();
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={6} canEdit
    initialScene={{ elements: [{ id: 'remote-after-cancel' }] as never, files: {} }} />);
  expect(state.elements.map(element => element.id)).toContain('remote-after-cancel');
});

it('does not save a multi-touch gesture until all pointers are released', async () => {
  await open();
  function pointerEvent(type: string, pointerId: number) {
    const event = new Event(type, { bubbles: true });
    Object.defineProperty(event, 'pointerId', { value: pointerId });
    return event;
  }
  const canvas = screen.getByTestId('drawing');
  await act(async () => {
    fireEvent(canvas, pointerEvent('pointerdown', 1));
    pointerDown();
    fireEvent(canvas, pointerEvent('pointerdown', 2));
    state.elements = [{ id: 'stroke' }];
    fireEvent(canvas, pointerEvent('pointerup', 1));
    pointerUp();
  });
  expect(state.mutateAsync).not.toHaveBeenCalled();
  await act(async () => {
    // The last pointer can be released outside the canvas.
    fireEvent(window, pointerEvent('pointerup', 2));
  });
  expect(state.mutateAsync).toHaveBeenCalledOnce();
});

it('keeps the screen dirty until saving succeeds and retains it on failure', async () => {
  const onDirtyChange = vi.fn().mockResolvedValue(undefined);
  let finish!: (value: { version: number }) => void;
  state.mutateAsync.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
  render(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={3} canEdit
    initialScene={{ elements: [], files: {} }} onDirtyChange={onDirtyChange} />);
  await screen.findByTestId('drawing');
  await act(async () => {});
  await stroke('pending');
  expect(onDirtyChange.mock.calls.map(call => call[0])).toEqual([true]);
  await act(async () => { finish({ version: 4 }); });
  expect(onDirtyChange.mock.calls.map(call => call[0])).toEqual([true, false]);
  state.mutateAsync.mockRejectedValueOnce(new Error('Offline'));
  await stroke('unsaved');
  expect(onDirtyChange.mock.calls.map(call => call[0])).toEqual([true, false, true]);
});

it('saves toolbar edits after a short debounce without requiring a pointer gesture', async () => {
  await open();
  vi.useFakeTimers();
  try {
    await act(async () => {
      state.props!.onChange!([], {} as never, {});
      state.elements = [{ id: 'toolbar-edit' }];
      state.props!.onChange!(state.elements as never, {} as never, {});
    });
    expect(state.mutateAsync).not.toHaveBeenCalled();
    await act(async () => { await vi.advanceTimersByTimeAsync(500); });
    expect(state.mutateAsync).toHaveBeenCalledOnce();
  } finally {
    vi.useRealTimers();
  }
});

it('keeps the initial viewport data stable when newer scenes arrive', async () => {
  const view = await open();
  const initialData = state.props!.initialData;
  expect(initialData).toMatchObject({
    appState: { activeTool: { type: 'freedraw', locked: true }, penMode: false },
  });
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={5} canEdit
    initialScene={{ elements: [{ id: 'remote' }] as never, files: {} }} />);
  expect(state.props!.initialData).toBe(initialData);
  expect(state.elements).toEqual([{ id: 'remote' }]);
});

it('does not serialize the whole scene for each move in an unfinished stroke', async () => {
  await open();
  act(() => { pointerDown(); });
  const stringify = vi.spyOn(JSON, 'stringify');
  try {
    for (let index = 0; index < 20; index += 1) {
      state.props!.onChange!([{ id: 'unfinished' }] as never, {} as never, {});
    }
    expect(stringify).not.toHaveBeenCalled();
    expect(state.mutateAsync).not.toHaveBeenCalled();
  } finally {
    stringify.mockRestore();
  }
  await act(async () => {
    state.elements = [{ id: 'completed' }];
    pointerUp();
  });
  expect(state.mutateAsync).toHaveBeenCalledOnce();
  expect(JSON.parse(state.mutateAsync.mock.calls[0][0].sceneJson).elements).toEqual([{ id: 'completed' }]);
});

it('limits cursor calls before the WebView bridge and sends the latest position', async () => {
  const moveCursor = vi.fn().mockResolvedValue(undefined);
  const hideCursor = vi.fn().mockResolvedValue(undefined);
  const view = render(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={3} canEdit
    initialScene={{ elements: [], files: {} }} moveCursor={moveCursor} hideCursor={hideCursor} />);
  await screen.findByTestId('drawing');
  vi.useFakeTimers();
  try {
    for (let index = 0; index < 20; index += 1) {
      state.props!.onPointerUpdate!({
        pointer: { x: index, y: index * 2, tool: 'pointer' },
        button: 'up', pointersMap: new Map(),
      });
    }
    expect(moveCursor).not.toHaveBeenCalled();
    await act(async () => { await vi.advanceTimersByTimeAsync(100); });
    expect(moveCursor).toHaveBeenCalledExactlyOnceWith(19, 38);

    state.props!.onPointerUpdate!({
      pointer: { x: 30, y: 40, tool: 'pointer' }, button: 'up', pointersMap: new Map(),
    });
    fireEvent.pointerLeave(screen.getByTestId('drawing').parentElement!);
    await act(async () => { await vi.advanceTimersByTimeAsync(100); });
    expect(moveCursor).toHaveBeenCalledOnce();
    expect(hideCursor).toHaveBeenCalledOnce();

    state.props!.onPointerUpdate!({
      pointer: { x: 50, y: 60, tool: 'pointer' }, button: 'up', pointersMap: new Map(),
    });
    view.unmount();
    await vi.advanceTimersByTimeAsync(100);
    expect(moveCursor).toHaveBeenCalledOnce();
  } finally {
    vi.useRealTimers();
  }
});

it('does not reinitialize or hide the cursor when DOM action proxies change', async () => {
  const onReady = vi.fn().mockResolvedValue(undefined);
  const hideCursor = vi.fn().mockResolvedValue(undefined);
  const props = {
    saveScene, lessonId: 'lesson-1', initialVersion: 3, canEdit: true,
    initialScene: { elements: [], files: {} }, onReady, hideCursor,
  };
  const view = render(<WhiteboardEditor {...props} />);
  await screen.findByTestId('drawing');
  await act(async () => {});
  expect(onReady).toHaveBeenCalledOnce();
  const nextReady = vi.fn().mockResolvedValue(undefined);
  const nextHide = vi.fn().mockResolvedValue(undefined);
  view.rerender(<WhiteboardEditor {...props} onReady={nextReady} hideCursor={nextHide} />);
  expect(nextReady).not.toHaveBeenCalled();
  expect(hideCursor).not.toHaveBeenCalled();
  fireEvent.pointerLeave(screen.getByTestId('drawing').parentElement!);
  expect(nextHide).toHaveBeenCalledOnce();
});

it('ignores cursor and viewport changes without serializing an unchanged drawing', async () => {
  await open();
  const elements = [{ id: 'existing' }] as never;
  const files = {};
  state.props!.onChange!(elements, {} as never, files);
  const stringify = vi.spyOn(JSON, 'stringify');
  try {
    for (let index = 0; index < 20; index += 1) {
      state.props!.onChange!(elements, {} as never, files);
    }
    expect(stringify).not.toHaveBeenCalled();
    expect(state.mutateAsync).not.toHaveBeenCalled();
  } finally {
    stringify.mockRestore();
  }
});

it('marks local changes as dirty during a stroke without sending an unfinished save', async () => {
  const onDirtyChange = vi.fn().mockResolvedValue(undefined);
  render(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={3} canEdit
    initialScene={{ elements: [], files: {} }} onDirtyChange={onDirtyChange} />);
  await screen.findByTestId('drawing');
  await act(async () => {});
  act(() => {
    pointerDown();
    state.elements = [{ id: 'unfinished' }];
    state.props!.onChange!(state.elements as never, {} as never, {});
  });
  expect(onDirtyChange).toHaveBeenCalledExactlyOnceWith(true);
  expect(state.mutateAsync).not.toHaveBeenCalled();
});

it('keeps drawing through capture loss and defers a remote scene until the pen is released', async () => {
  const view = await open();
  const canvas = screen.getByTestId('drawing');
  await act(async () => {
    fireEvent(canvas, nativePointerEvent('pointerdown', 7));
    pointerDown();
    state.elements = [{ id: 'unfinished-line' }];
    fireEvent(canvas, nativePointerEvent('lostpointercapture', 7));
  });
  expect(state.mutateAsync).not.toHaveBeenCalled();
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={5} canEdit
    initialScene={{ elements: [{ id: 'remote' }] as never, files: {} }} />);
  expect(state.updateScene.mock.calls.filter(([update]) => update.elements)).toHaveLength(0);

  await act(async () => {
    state.elements = [{ id: 'completed-line' }];
    fireEvent(window, nativePointerEvent('pointerup', 7));
    pointerUp();
  });
  expect(state.mutateAsync).toHaveBeenCalledOnce();
  expect(JSON.parse(state.mutateAsync.mock.calls[0][0].sceneJson).elements)
    .toEqual([{ id: 'remote' }, { id: 'completed-line' }]);
});

it('does not replace the scene when a previous save finishes during the next pen stroke', async () => {
  let finish!: (value: { version: number }) => void;
  state.mutateAsync.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
  await open();
  await stroke('first');
  const canvas = screen.getByTestId('drawing');
  await act(async () => {
    fireEvent(canvas, nativePointerEvent('pointerdown', 8));
    pointerDown();
    state.elements = [...state.elements, { id: 'second-unfinished' }];
    fireEvent(canvas, nativePointerEvent('lostpointercapture', 8));
  });
  await act(async () => { finish({ version: 4 }); });
  expect(state.updateScene.mock.calls.filter(([update]) => update.elements)).toHaveLength(0);
  expect(state.mutateAsync).toHaveBeenCalledOnce();

  await act(async () => {
    state.elements = [{ id: 'first' }, { id: 'second-completed' }];
    fireEvent(window, nativePointerEvent('pointerup', 8));
    pointerUp();
  });
  expect(state.mutateAsync).toHaveBeenCalledTimes(2);
  expect(JSON.parse(state.mutateAsync.mock.calls[1][0].sceneJson).elements)
    .toEqual([{ id: 'first' }, { id: 'second-completed' }]);
});

it('blocks remote scene replacement as soon as the physical pointer goes down', async () => {
  const view = await open();
  const canvas = screen.getByTestId('drawing');
  fireEvent(canvas, nativePointerEvent('pointerdown', 9));
  view.rerender(<WhiteboardEditor saveScene={saveScene} lessonId="lesson-1" initialVersion={5} canEdit
    initialScene={{ elements: [{ id: 'remote' }] as never, files: {} }} />);
  expect(state.updateScene.mock.calls.filter(([update]) => update.elements)).toHaveLength(0);
});
