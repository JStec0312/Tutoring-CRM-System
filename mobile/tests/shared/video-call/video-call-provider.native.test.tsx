// @vitest-environment jsdom
import { useEffect } from 'react';
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { VideoCallProvider, useVideoCall } from '@/shared/video-call/providers/video-call-provider.native';
import { ActiveCallBar } from '@/shared/video-call/components/active-call-bar.native';
import { RoomEvent } from 'livekit-client';

const state = vi.hoisted(() => ({
  start: vi.fn<() => Promise<void>>(),
  stop: vi.fn<() => Promise<void>>(),
  connect: vi.fn<() => Promise<void>>(),
  navigate: vi.fn(),
  roles: ['Tutor'],
  order: [] as string[],
  rooms: [] as {
    connect: ReturnType<typeof vi.fn>;
    disconnect: ReturnType<typeof vi.fn>;
    localParticipant: { isMicrophoneEnabled: boolean };
    emit: (event: string) => void;
  }[],
}));

vi.mock('react-native', () => vi.importActual('react-native-web'));
vi.mock('react-native-safe-area-context', async () => {
  const { View } = await vi.importActual<typeof import('react-native')>('react-native-web');
  return { SafeAreaView: View };
});
vi.mock('expo-router', () => ({ useRouter: () => ({ navigate: state.navigate }) }));
vi.mock('@/shared/session/AuthProvider', () => ({ useAuth: () => ({ roles: state.roles }) }));

vi.mock('livekit-client', async () => {
  const actual = await vi.importActual<typeof import('livekit-client')>('livekit-client');

  class Room {
    private listeners = new Map<string, () => void>();
    localParticipant = { isMicrophoneEnabled: false };
    connect = vi.fn(() => {
      state.order.push('connect');
      return state.connect();
    });
    disconnect = vi.fn(async () => {
      state.order.push('disconnect');
      this.emit(actual.RoomEvent.Disconnected);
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

  return { ...actual, Room };
});

vi.mock('@livekit/react-native', async () => {
  const { createContext } = await import('react');
  return {
    RoomContext: createContext(undefined),
    AudioSession: {
      startAudioSession: state.start,
      stopAudioSession: state.stop,
    },
  };
});

let call: ReturnType<typeof useVideoCall>;

function SessionProbe({ showLesson = true }: { showLesson?: boolean }) {
  const context = useVideoCall();

  useEffect(() => {
    call = context;
  }, [context]);

  return (
    <>
      <span data-testid="lesson">{context.lessonId ?? 'none'}</span>
      <span data-testid="connected">{String(Boolean(context.room))}</span>
      <span data-testid="connecting">{String(context.isConnecting)}</span>
      {showLesson && <p>Lesson view</p>}
      {!showLesson && <p>Calendar view</p>}
      <ActiveCallBar />
    </>
  );
}

const options = {
  lessonId: 'lesson-1',
  serverUrl: 'wss://livekit.test',
  accessToken: 'test-token',
};

function showApp(showLesson = true) {
  return render(
    <VideoCallProvider><SessionProbe showLesson={showLesson} /></VideoCallProvider>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  state.rooms.length = 0;
  state.order.length = 0;
  state.roles = ['Tutor'];
  state.start.mockReset().mockImplementation(async () => { state.order.push('audio-start'); });
  state.stop.mockReset().mockImplementation(async () => { state.order.push('audio-stop'); });
  state.connect.mockReset().mockResolvedValue(undefined);
});

afterEach(async () => {
  cleanup();
  await act(async () => { await Promise.resolve(); });
});

it('starts native audio before connecting and leaves devices disabled', async () => {
  showApp();
  await act(async () => { await call.joinCall(options); });

  expect(state.order).toEqual(['audio-start', 'connect']);
  expect(state.rooms[0].connect).toHaveBeenCalledWith(options.serverUrl, options.accessToken);
  expect(state.rooms[0].localParticipant.isMicrophoneEnabled).toBe(false);
  expect(screen.getByTestId('connected').textContent).toBe('true');
});

it('preserves the same Room, microphone state and audio across calendar navigation', async () => {
  const app = showApp();
  await act(async () => { await call.joinCall(options); });
  const originalRoom = call.room;
  state.rooms[0].localParticipant.isMicrophoneEnabled = true;

  app.rerender(<VideoCallProvider><SessionProbe showLesson={false} /></VideoCallProvider>);

  expect(screen.getByText('Calendar view')).toBeTruthy();
  expect(call.room).toBe(originalRoom);
  expect(state.rooms[0].localParticipant.isMicrophoneEnabled).toBe(true);
  expect(state.start).toHaveBeenCalledOnce();
  expect(state.stop).not.toHaveBeenCalled();
  expect(state.rooms[0].disconnect).not.toHaveBeenCalled();

  app.rerender(<VideoCallProvider><SessionProbe /></VideoCallProvider>);
  expect(call.room).toBe(originalRoom);
  expect(state.rooms[0].connect).toHaveBeenCalledOnce();
});

it('allows returning to the tutor lesson and leaving from the calendar', async () => {
  showApp(false);
  await act(async () => { await call.joinCall(options); });

  fireEvent.click(screen.getByRole('button', { name: 'Return to call' }));
  expect(state.navigate).toHaveBeenCalledWith('/tutor/live-lesson');

  fireEvent.click(screen.getByRole('button', { name: 'Leave call' }));
  await waitFor(() => expect(state.stop).toHaveBeenCalledOnce());
  expect(state.rooms[0].disconnect).toHaveBeenCalledOnce();
  expect(screen.queryByText('Call in progress')).toBeNull();
});

it('returns a student to the student lesson route', async () => {
  state.roles = ['Student'];
  showApp(false);
  await act(async () => { await call.joinCall(options); });

  fireEvent.click(screen.getByRole('button', { name: 'Return to call' }));
  expect(state.navigate).toHaveBeenCalledWith('/student/live-lesson');
});

it('disconnects and stops audio when the authenticated layout unmounts', async () => {
  const app = showApp();
  await act(async () => { await call.joinCall(options); });
  app.unmount();

  await waitFor(() => expect(state.stop).toHaveBeenCalledOnce());
  expect(state.rooms[0].disconnect).toHaveBeenCalledOnce();
});

it('rejects a token response that arrives after logout', async () => {
  const app = showApp();
  const delayedJoin = call.joinCall;
  app.unmount();

  await expect(delayedJoin(options)).rejects.toThrow('The call session is no longer available.');
  expect(state.rooms).toHaveLength(0);
  expect(state.start).not.toHaveBeenCalled();
});

it('does not connect when starting native audio fails and permits retry', async () => {
  state.start.mockRejectedValueOnce(new Error('Audio unavailable'));
  showApp();

  await act(async () => {
    await expect(call.joinCall(options)).rejects.toThrow('Audio unavailable');
  });

  expect(state.rooms[0].connect).not.toHaveBeenCalled();
  expect(state.stop).toHaveBeenCalledOnce();
  expect(screen.getByRole('alert').textContent).toContain('Could not start the call audio session');

  await act(async () => { await call.joinCall(options); });
  expect(screen.getByTestId('connected').textContent).toBe('true');
});

it('cleans up connection failure and allows another attempt', async () => {
  state.connect.mockRejectedValueOnce(new Error('Connection failed'));
  showApp();

  await act(async () => {
    await expect(call.joinCall(options)).rejects.toThrow('Connection failed');
  });

  expect(state.stop).toHaveBeenCalledOnce();
  expect(screen.getByTestId('lesson').textContent).toBe('none');
  await act(async () => { await call.joinCall(options); });
  expect(screen.getByTestId('connected').textContent).toBe('true');
});

it('cancels while audio is starting without connecting afterward', async () => {
  let finishStarting!: () => void;
  state.start.mockImplementationOnce(
    () => new Promise<void>(resolve => { finishStarting = resolve; }),
  );
  showApp();

  let pendingJoin!: Promise<void>;
  act(() => { pendingJoin = call.joinCall(options); });
  await waitFor(() => expect(state.start).toHaveBeenCalledOnce());

  let pendingLeave!: Promise<void>;
  act(() => { pendingLeave = call.leaveCall(); });
  await act(async () => {
    finishStarting();
    await Promise.all([pendingJoin, pendingLeave]);
  });

  expect(state.rooms[0].connect).not.toHaveBeenCalled();
  expect(state.stop).toHaveBeenCalledOnce();
  expect(screen.getByTestId('lesson').textContent).toBe('none');
});

it('waits for old audio cleanup before a new session starts', async () => {
  let finishStopping!: () => void;
  state.stop.mockImplementationOnce(
    () => new Promise<void>(resolve => { finishStopping = resolve; }),
  );
  showApp();
  await act(async () => { await call.joinCall(options); });

  let leaving!: Promise<void>;
  act(() => { leaving = call.leaveCall(); });
  await waitFor(() => expect(state.stop).toHaveBeenCalledOnce());

  let joining!: Promise<void>;
  act(() => { joining = call.joinCall({ ...options, lessonId: 'lesson-2' }); });
  expect(state.start).toHaveBeenCalledOnce();

  await act(async () => {
    finishStopping();
    await Promise.all([leaving, joining]);
  });

  expect(state.start).toHaveBeenCalledTimes(2);
  expect(screen.getByTestId('lesson').textContent).toBe('lesson-2');
  expect(state.rooms[1].disconnect).not.toHaveBeenCalled();
});

it('prevents duplicate joins and clears a fatal disconnection with audio cleanup', async () => {
  showApp();
  await act(async () => { await call.joinCall(options); });

  await expect(call.joinCall(options)).rejects.toThrow('Leave the current call');
  expect(state.rooms).toHaveLength(1);

  await act(async () => { state.rooms[0].emit(RoomEvent.Disconnected); });
  await waitFor(() => expect(state.stop).toHaveBeenCalledOnce());
  expect(screen.getByTestId('lesson').textContent).toBe('none');
  expect(screen.getByRole('alert').textContent).toContain('The call was disconnected');

  fireEvent.click(screen.getByRole('button', { name: 'Dismiss call message' }));
  expect(screen.queryByRole('alert')).toBeNull();
});

it('does not restore a canceled connect result or stop a newer call', async () => {
  let finishConnecting!: () => void;
  state.connect.mockImplementationOnce(
    () => new Promise<void>(resolve => { finishConnecting = resolve; }),
  );
  showApp();

  let oldJoin!: Promise<void>;
  act(() => { oldJoin = call.joinCall(options); });
  await waitFor(() => expect(state.rooms[0].connect).toHaveBeenCalledOnce());

  await act(async () => { await call.leaveCall(); });
  await act(async () => {
    await call.joinCall({ ...options, lessonId: 'lesson-2' });
  });
  await act(async () => {
    finishConnecting();
    await oldJoin;
  });

  expect(screen.getByTestId('lesson').textContent).toBe('lesson-2');
  expect(screen.getByTestId('connected').textContent).toBe('true');
  expect(state.stop).toHaveBeenCalledOnce();
  expect(state.rooms[1].disconnect).not.toHaveBeenCalled();
});
