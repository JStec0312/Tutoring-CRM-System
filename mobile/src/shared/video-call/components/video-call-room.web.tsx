import '@livekit/components-styles';

import { useEffect, useState } from 'react';
import {
  ControlBar,
  GridLayout,
  ParticipantTile,
  useTracks,
} from '@livekit/components-react';
import { MediaDeviceFailure, RoomEvent, Track } from 'livekit-client';
import { useVideoCall } from '../providers/video-call-provider.web';

export function VideoCallRoom() {
  const { room } = useVideoCall();
  const [errorMessage, setErrorMessage] = useState('');

  const tracks = useTracks([
    { source: Track.Source.Camera, withPlaceholder: true },
    { source: Track.Source.ScreenShare, withPlaceholder: false },
  ]);

  useEffect(() => {
    if (!room) {
      return;
    }

    function handleMediaDeviceError(error: Error) {
      const failure = MediaDeviceFailure.getFailure(error);

      if (failure === MediaDeviceFailure.PermissionDenied) {
        setErrorMessage(
          'Camera or microphone access was denied. Check your browser permissions.',
        );
      } else if (failure === MediaDeviceFailure.NotFound) {
        setErrorMessage(
          'Camera or microphone was not found. Check your connected devices.',
        );
      } else if (failure === MediaDeviceFailure.DeviceInUse) {
        setErrorMessage(
          'Camera or microphone is unavailable. Close other apps using the device.',
        );
      } else {
        setErrorMessage(
          'Could not access the camera or microphone. Check your devices.',
        );
      }
    }

    room.on(RoomEvent.MediaDevicesError, handleMediaDeviceError);

    return () => {
      room.off(RoomEvent.MediaDevicesError, handleMediaDeviceError);
    };
  }, [room]);

  return (
    <div
      data-lk-theme="default"
      style={{
        width: '100%',
        height: 'min(600px, 75dvh)',
        display: 'flex',
        flexDirection: 'column',
      }}
    >
      {errorMessage && (
        <p role="alert" style={{ color: '#9d2525', padding: 12 }}>
          {errorMessage}
        </p>
      )}

      <div style={{ flex: 1, minHeight: 0 }}>
        <GridLayout tracks={tracks}>
          <ParticipantTile />
        </GridLayout>
      </div>

      <ControlBar
        controls={{
          microphone: true,
          camera: true,
          screenShare: true,
          chat: false,
          leave: true,
        }}
      />
    </div>
  );
}