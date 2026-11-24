import '@livekit/components-styles';
import { useState } from 'react';
import { LiveKitRoom, VideoConference } from '@livekit/components-react';
import { DisconnectReason, MediaDeviceFailure } from 'livekit-client';
import type { VideoCallRoomProps } from '../models/video-call-room-props';

export function VideoCallRoom({ serverUrl, accessToken, onLeave }: VideoCallRoomProps) {
  const [disconnected, setDisconnected] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');

  function handleConnectionError() {
    setErrorMessage('Could not establish the call connection. Leave and try joining again.');
  }

  function handleDisconnected(reason?: DisconnectReason) {
    if (reason === DisconnectReason.CLIENT_INITIATED) {
      onLeave();
      return;
    }

    setDisconnected(true);
    setErrorMessage('The call was disconnected. Leave and join again to retry.');
  }

  function handleMediaDeviceFailure(failure?: MediaDeviceFailure) {
    if (failure === MediaDeviceFailure.PermissionDenied) {
      setErrorMessage('Camera or microphone access was denied. Allow access in your browser site settings, then enable the device again.');
    } else if (failure === MediaDeviceFailure.NotFound) {
      setErrorMessage('The selected camera or microphone was not found. Check that the device is connected.');
    } else if (failure === MediaDeviceFailure.DeviceInUse) {
      setErrorMessage('The camera or microphone is unavailable. Close other apps using the device and try again.');
    } else {
      setErrorMessage('Could not access the camera or microphone. Check your devices and browser permissions.');
    }
  }

  return (
    <div style={{ width: '100%' }}>
      {errorMessage && <p role="alert" style={{ color: '#9d2525', padding: 12 }}>{errorMessage}</p>}
      <button type="button" onClick={onLeave} style={{ minHeight: 48, padding: '12px 20px', marginBlock: 8, font: 'inherit' }}>Leave call</button>
      {!disconnected && (
        <LiveKitRoom
          serverUrl={serverUrl}
          token={accessToken}
          connect
          audio={true}
          video={false}
          onDisconnected={handleDisconnected}
          onError={handleConnectionError}
          onMediaDeviceFailure={handleMediaDeviceFailure}
          data-lk-theme="default"
          style={{ width: '100%', height: 'min(600px, 75dvh)' }}
        >
          <VideoConference />
        </LiveKitRoom>
      )}
    </div>
  );
}
