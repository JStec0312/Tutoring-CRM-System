// @vitest-environment jsdom
import { describe, expect, it, vi } from 'vitest';
import { mergeWhiteboardScenes } from '@/shared/whiteboard/realtime/merge-whiteboard-scenes';
import type { WhiteboardScene } from '@/shared/whiteboard/types/whiteboard-scene';

// The package checks canvas capabilities at import; reconciliation itself is pure.
vi.hoisted(() => {
  Object.defineProperty(HTMLCanvasElement.prototype, 'getContext', { value: () => ({}) });
});

function scene(id: string, version = 1, isDeleted = false, versionNonce = 1): WhiteboardScene {
  return { elements: [{
    id, type: 'rectangle', x: 0, y: 0, width: 100, height: 100,
    version, versionNonce, isDeleted, index: 'a0', updated: 1700000000000,
  }] as unknown as WhiteboardScene['elements'], files: {} };
}

describe('Excalidraw reconciliation', () => {
  it('preserves independent local and remote elements', () => {
    const merged = mergeWhiteboardScenes(scene('local'), scene('remote'));
    expect(merged.elements?.map(element => element.id).sort()).toEqual(['local', 'remote']);
  });

  it('keeps a newer deletion instead of restoring an old element', () => {
    const merged = mergeWhiteboardScenes(scene('shape'), scene('shape', 2, true));
    expect(merged.elements).toHaveLength(1);
    expect(merged.elements?.[0].isDeleted).toBe(true);
    expect(merged.elements?.[0].version).toBe(2);
  });

  it('resolves equal-version concurrent edits identically in either order', () => {
    const a = scene('shape', 2, false, 10);
    const b = scene('shape', 2, true, 20);
    expect(mergeWhiteboardScenes(a, b)).toEqual(mergeWhiteboardScenes(b, a));
  });

  it('retains both participants image files', () => {
    const local = { ...scene('local'), files: { a: { id: 'a' } } } as unknown as WhiteboardScene;
    const remote = { ...scene('remote'), files: { b: { id: 'b' } } } as unknown as WhiteboardScene;
    expect(Object.keys(mergeWhiteboardScenes(local, remote).files ?? {}).sort()).toEqual(['a', 'b']);
  });
});
