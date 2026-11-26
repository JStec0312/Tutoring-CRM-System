// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { VideoCallRoom } from '@/shared/video-call/components/video-call-room.native';

const state = vi.hoisted(() => ({
  request: vi.fn(), start: vi.fn(), stop: vi.fn(), leave: vi.fn(),
  camera: vi.fn(), microphone: vi.fn(), settings: vi.fn(),
  roomProps: {} as Record<string, unknown>,
}));

vi.mock('react-native', async () => {
  const actual = await vi.importActual<typeof import('react-native')>('react-native-web');
  return {
    ...actual,
    Platform: { ...actual.Platform, OS: 'android' },
    Linking: { ...actual.Linking, openSettings: state.settings },
    PermissionsAndroid: {
      PERMISSIONS: { CAMERA: 'camera', RECORD_AUDIO: 'microphone' },
      RESULTS: { GRANTED: 'granted', DENIED: 'denied', NEVER_ASK_AGAIN: 'never_ask_again' },
      request: state.request,
    },
  };
});
vi.mock('@livekit/react-native', () => ({
  AudioSession: { startAudioSession: state.start, stopAudioSession: state.stop },
  LiveKitRoom: (props: Record<string, unknown> & { children?: React.ReactNode }) => {
    state.roomProps = props;
    return <div>{props.children}</div>;
  },
  VideoTrack: () => <div>Native video</div>,
  isTrackReference: () => false,
  useConnectionState: () => 'connected',
  useLocalParticipant: () => ({
    localParticipant: { setCameraEnabled: state.camera, setMicrophoneEnabled: state.microphone },
    isCameraEnabled: false, isMicrophoneEnabled: false,
  }),
  useTracks: () => [{ participant: { name: 'dev-tutor', identity: 'private-account-id', isLocal: true } }],
}));

beforeEach(() => {
  vi.clearAllMocks();
  state.request.mockResolvedValue('granted');
  state.start.mockResolvedValue(undefined);
  state.stop.mockResolvedValue(undefined);
  state.camera.mockResolvedValue(undefined);
  state.microphone.mockResolvedValue(undefined);
  state.roomProps = {};
});
afterEach(async () => {
  cleanup();
  await act(async () => { await Promise.resolve(); });
});

function showRoom() {
  return render(<VideoCallRoom onLeave={state.leave} />);
}

it('renders device controls and username without owning the audio session', async () => {
  showRoom();
  await screen.findByText('Connected');
  expect(state.start).not.toHaveBeenCalled();
  expect(screen.getByText('dev-tutor (you)')).toBeTruthy();
  expect(screen.queryByText('private-account-id')).toBeNull();
  expect(state.request).not.toHaveBeenCalled();
});

it('requests the system camera permission before publishing video', async () => {
  showRoom();
  fireEvent.click(await screen.findByRole('button', { name: 'Turn camera on' }));
  await waitFor(() => expect(state.camera).toHaveBeenCalledWith(true, { facingMode: 'user' }));
  expect(state.request).toHaveBeenCalledWith('camera');
});

it('requests microphone permission independently', async () => {
  showRoom();
  fireEvent.click(await screen.findByRole('button', { name: 'Turn microphone on' }));
  await waitFor(() => expect(state.microphone).toHaveBeenCalledWith(true));
  expect(state.request).toHaveBeenCalledWith('microphone');
  expect(state.camera).not.toHaveBeenCalled();
});

it('keeps the camera off when permission is denied and allows another attempt', async () => {
  state.request.mockResolvedValueOnce('denied');
  showRoom();
  fireEvent.click(await screen.findByRole('button', { name: 'Turn camera on' }));
  await screen.findByText('Camera access was denied. You can still participate with this device off.');
  expect(state.camera).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole('button', { name: 'Turn camera on' }));
  await waitFor(() => expect(state.camera).toHaveBeenCalledOnce());
});

it('offers system settings when permission is permanently blocked', async () => {
  state.request.mockResolvedValue('never_ask_again');
  state.settings.mockResolvedValue(undefined);
  showRoom();
  fireEvent.click(await screen.findByRole('button', { name: 'Turn camera on' }));
  fireEvent.click(await screen.findByRole('button', { name: 'Open app settings' }));
  expect(state.settings).toHaveBeenCalledOnce();
  expect(state.camera).not.toHaveBeenCalled();
});

it('does not publish after leaving while a permission prompt is pending', async () => {
  let resolvePermission!: (value: string) => void;
  state.request.mockImplementation(() => new Promise<string>(resolve => { resolvePermission = resolve; }));
  const view = showRoom();
  fireEvent.click(await screen.findByRole('button', { name: 'Turn camera on' }));
  view.unmount();
  await act(async () => { resolvePermission('granted'); });
  expect(state.camera).not.toHaveBeenCalled();
  expect(state.stop).not.toHaveBeenCalled();
});

it('uses the provider leave callback', async () => {
  showRoom();
  fireEvent.click(await screen.findByRole('button', { name: 'Leave call' }));
  expect(state.leave).toHaveBeenCalledOnce();
  expect(state.stop).not.toHaveBeenCalled();
});
