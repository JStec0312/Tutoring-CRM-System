// @vitest-environment jsdom
import { useEffect } from 'react';
import { act, cleanup, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import {
  VideoCallProvider,
  useVideoCall,
} from '@/shared/video-call/providers/video-call-provider.web';

const state = vi.hoisted(() => ({
  connect: vi.fn<() => Promise<void>>(),
  rooms: [] as {
    connect: ReturnType<typeof vi.fn>;
    disconnect: ReturnType<typeof vi.fn>;
    emit: (event: string) => void;
  }[],
}));

vi.mock('livekit-client', () => {
  class Room {
    private listeners = new Map<string, () => void>();
    connect = vi.fn(() => state.connect());
    disconnect = vi.fn(async () => {
      this.emit('disconnected');
    });

    constructor() {
      state.rooms.push(this);
    }

    on(event: string, listener: () => void) {
      this.listeners.set(event, listener);
      return this;
    }

    emit(event: string) {
      this.listeners.get(event)?.();
    }
  }

  return { Room, RoomEvent: { Disconnected: 'disconnected' } };
});

vi.mock('@livekit/components-react', async () => {
  const { createContext } = await import('react');

  return {
    RoomContext: createContext(undefined),
    RoomAudioRenderer: () => <div data-testid="call-audio" />,
    StartAudio: () => null,
  };
});

let call: ReturnType<typeof useVideoCall>;

function Controls() {
  const context = useVideoCall();

  useEffect(() => {
    call = context;
  }, [context]);

  return (
    <div>
      <span data-testid="lesson">{context.lessonId ?? 'none'}</span>
      <span data-testid="connecting">{String(context.isConnecting)}</span>
      <span data-testid="connected">{String(Boolean(context.room))}</span>
    </div>
  );
}

const options = {
  lessonId: 'lesson-1',
  serverUrl: 'wss://livekit.test',
  accessToken: 'test-token',
};

beforeEach(() => {
  state.rooms.length = 0;
  state.connect.mockReset();
  state.connect.mockResolvedValue(undefined);
});

afterEach(cleanup);

it('keeps the same call and audio when the lesson view is replaced', async () => {
  const view = render(
    <VideoCallProvider>
      <Controls />
      <p>Lesson screen</p>
    </VideoCallProvider>,
  );

  await act(async () => { await call.joinCall(options); });
  const audio = screen.getByTestId('call-audio');

  view.rerender(
    <VideoCallProvider>
      <Controls />
      <p>Calendar screen</p>
    </VideoCallProvider>,
  );

  expect(screen.getByTestId('connected').textContent).toBe('true');
  expect(screen.getByTestId('lesson').textContent).toBe('lesson-1');
  expect(screen.getByTestId('call-audio')).toBe(audio);
  expect(state.rooms).toHaveLength(1);
  expect(state.rooms[0].connect).toHaveBeenCalledWith(
    options.serverUrl,
    options.accessToken,
  );
  expect(state.rooms[0].disconnect).not.toHaveBeenCalled();
});

it('does not disconnect on browser visibility changes', async () => {
  render(<VideoCallProvider><Controls /></VideoCallProvider>);
  await act(async () => { await call.joinCall(options); });

  act(() => { document.dispatchEvent(new Event('visibilitychange')); });

  expect(state.rooms[0].disconnect).not.toHaveBeenCalled();
  expect(screen.getByTestId('connected').textContent).toBe('true');
});

it('disconnects and removes audio when the user leaves', async () => {
  render(<VideoCallProvider><Controls /></VideoCallProvider>);
  await act(async () => { await call.joinCall(options); });
  await act(async () => { await call.leaveCall(); });

  expect(state.rooms[0].disconnect).toHaveBeenCalledOnce();
  expect(screen.getByTestId('lesson').textContent).toBe('none');
  expect(screen.queryByTestId('call-audio')).toBeNull();
});

it('disconnects when the authenticated layout is unmounted', async () => {
  const view = render(<VideoCallProvider><Controls /></VideoCallProvider>);
  await act(async () => { await call.joinCall(options); });

  view.unmount();

  expect(state.rooms[0].disconnect).toHaveBeenCalledOnce();
});

it('rejects a late join request after the provider has been unmounted', async () => {
  const view = render(<VideoCallProvider><Controls /></VideoCallProvider>);
  const joinAfterTokenArrives = call.joinCall;
  view.unmount();

  await expect(joinAfterTokenArrives(options)).rejects.toThrow(
    'The call session is no longer available.',
  );
  expect(state.rooms).toHaveLength(0);
});

it('cleans up a failed connection and allows another attempt', async () => {
  state.connect.mockRejectedValueOnce(new Error('Connection failed'));
  render(<VideoCallProvider><Controls /></VideoCallProvider>);

  await act(async () => {
    await expect(call.joinCall(options)).rejects.toThrow('Connection failed');
  });

  expect(screen.getByTestId('lesson').textContent).toBe('none');
  expect(screen.getByTestId('connecting').textContent).toBe('false');
  expect(state.rooms[0].disconnect).toHaveBeenCalledOnce();

  await act(async () => { await call.joinCall(options); });

  expect(screen.getByTestId('connected').textContent).toBe('true');
});

it('does not restore a canceled connection or clear a newer call', async () => {
  let finishConnecting!: () => void;
  state.connect.mockImplementationOnce(
    () => new Promise<void>(resolve => { finishConnecting = resolve; }),
  );
  render(<VideoCallProvider><Controls /></VideoCallProvider>);

  let pendingJoin!: Promise<void>;
  act(() => { pendingJoin = call.joinCall(options); });

  await act(async () => { await call.leaveCall(); });
  await act(async () => {
    await call.joinCall({ ...options, lessonId: 'lesson-2' });
  });
  await act(async () => {
    finishConnecting();
    await pendingJoin;
  });

  expect(screen.getByTestId('lesson').textContent).toBe('lesson-2');
  expect(screen.getByTestId('connected').textContent).toBe('true');
  expect(state.rooms[1].disconnect).not.toHaveBeenCalled();
});

it('prevents duplicate joins while a connection is pending', async () => {
  let finishConnecting!: () => void;
  state.connect.mockImplementationOnce(
    () => new Promise<void>(resolve => { finishConnecting = resolve; }),
  );
  render(<VideoCallProvider><Controls /></VideoCallProvider>);

  let pendingJoin!: Promise<void>;
  act(() => { pendingJoin = call.joinCall(options); });

  await expect(call.joinCall(options)).rejects.toThrow(
    'Leave the current call before joining another one.',
  );

  await act(async () => {
    finishConnecting();
    await pendingJoin;
  });
  expect(state.rooms).toHaveLength(1);
});

it('clears the session after an unrecoverable disconnection', async () => {
  render(<VideoCallProvider><Controls /></VideoCallProvider>);
  await act(async () => { await call.joinCall(options); });

  act(() => { state.rooms[0].emit('disconnected'); });

  expect(screen.getByTestId('lesson').textContent).toBe('none');
  expect(screen.getByTestId('connected').textContent).toBe('false');
  expect(screen.queryByTestId('call-audio')).toBeNull();
});
