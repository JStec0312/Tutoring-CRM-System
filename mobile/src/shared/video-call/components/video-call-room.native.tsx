import { useEffect, useRef, useState } from 'react';
import { Linking, StyleSheet, Text, View } from 'react-native';
import {
  VideoTrack, isTrackReference, useConnectionState,
  useLocalParticipant, useTracks, type TrackReferenceOrPlaceholder,
} from '@livekit/react-native';
import { ConnectionState, LocalVideoTrack, Track } from 'livekit-client';
import { WorkspaceButton, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { requestCallPermission } from '../models/request-call-permission.native';

function ParticipantVideo({ track }: { track: TrackReferenceOrPlaceholder }) {
  let name = track.participant.name || 'Participant';
  if (track.participant.isLocal) name += ' (you)';

  let video = <View style={styles.placeholder}><Text style={styles.lightText}>Camera off</Text></View>;
  if (isTrackReference(track) && !track.publication.isMuted) {
    video = <VideoTrack trackRef={track} style={styles.video} objectFit="cover" />;
  }

  return <View style={styles.tile}>
    {video}
    <Text style={styles.participantName}>{name}</Text>
  </View>;
}

function RoomContent() {
  const connection = useConnectionState();
  const { localParticipant, isCameraEnabled, isMicrophoneEnabled, cameraTrack } = useLocalParticipant();
  const tracks = useTracks([{ source: Track.Source.Camera, withPlaceholder: true }], { onlySubscribed: false });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [frontCamera, setFrontCamera] = useState(() => {
    return cameraTrack?.track?.mediaStreamTrack.getSettings().facingMode !== 'environment';
  });
  const inFlight = useRef(false);
  const mounted = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => { mounted.current = false; };
  }, []);
  const connected = connection === ConnectionState.Connected;
  const localTrack = tracks.find(track => track.participant.isLocal);
  const remoteTracks = tracks.filter(track => !track.participant.isLocal);
  let status = 'Connecting…';
  if (connected) status = 'Connected';
  else if (connection === ConnectionState.Reconnecting || connection === ConnectionState.SignalReconnecting) status = 'Reconnecting…';
  else if (connection === ConnectionState.Disconnected) status = 'Disconnected';

  async function changeDevice(device: 'camera' | 'microphone' | 'switch-camera') {
    if (inFlight.current || !connected) return;
    inFlight.current = true;
    setBusy(true);
    setError('');
    try {
      if (device === 'camera') {
        if (!isCameraEnabled) await requestCallPermission('camera');
        if (!mounted.current) return;
        let facingMode: 'user' | 'environment' = 'environment';
        if (frontCamera) facingMode = 'user';
        await localParticipant.setCameraEnabled(!isCameraEnabled, { facingMode });
      } else if (device === 'microphone') {
        if (!isMicrophoneEnabled) await requestCallPermission('microphone');
        if (!mounted.current) return;
        await localParticipant.setMicrophoneEnabled(!isMicrophoneEnabled);
      } else {
        const video = cameraTrack?.track;
        if (video instanceof LocalVideoTrack) {
          const nextFrontCamera = !frontCamera;
          let facingMode: 'user' | 'environment' = 'environment';
          if (nextFrontCamera) facingMode = 'user';
          await video.restartTrack({ facingMode });
          setFrontCamera(nextFrontCamera);
        }
      }
    } catch (failure) {
      if (!mounted.current) return;
      if (failure instanceof Error) setError(failure.message);
      else setError('Could not update the camera or microphone.');
    } finally {
      inFlight.current = false;
      if (mounted.current) setBusy(false);
    }
  }

  let microphoneLabel = 'Turn microphone on';
  if (isMicrophoneEnabled) microphoneLabel = 'Mute microphone';
  let cameraLabel = 'Turn camera on';
  if (isCameraEnabled) cameraLabel = 'Turn camera off';

  return <View style={ui.stack}>
    <Text accessibilityLiveRegion="polite" style={ui.body}>{status}</Text>
    {remoteTracks.length === 0 && <View style={styles.tile}>
      <View style={styles.placeholder}><Text style={styles.lightText}>Waiting for the other participant…</Text></View>
    </View>}
    {remoteTracks.map(track => <ParticipantVideo key={track.participant.identity} track={track} />)}
    {localTrack && <View style={styles.localPreview}><ParticipantVideo track={localTrack} /></View>}
    {!!error && <View style={ui.stack}>
      <Text accessibilityRole="alert" style={ui.error}>{error}</Text>
      <WorkspaceButton label="Open app settings" onPress={() => {
        void Linking.openSettings().catch(() => setError('Could not open app settings. Open them from your device settings.'));
      }} />
    </View>}
    <View style={ui.row}>
      <WorkspaceButton label={microphoneLabel} disabled={busy || !connected} onPress={() => { void changeDevice('microphone'); }} />
      <WorkspaceButton label={cameraLabel} disabled={busy || !connected} onPress={() => { void changeDevice('camera'); }} />
      <WorkspaceButton label="Switch camera" disabled={busy || !connected || !isCameraEnabled} onPress={() => { void changeDevice('switch-camera'); }} />
    </View>
    {busy && <Text accessibilityLiveRegion="polite" style={ui.body}>Updating device…</Text>}
  </View>;
}

export function VideoCallRoom({ onLeave }: { onLeave: () => void }) {
  return <View style={styles.room}>
    <RoomContent />
    <WorkspaceButton label="Leave call" onPress={onLeave} />
  </View>;
}

const styles = StyleSheet.create({
  room: { width: '100%', padding: 12, gap: 12 },
  tile: { minHeight: 180, backgroundColor: '#17191f', borderRadius: 12, overflow: 'hidden' },
  video: { height: 240, width: '100%' },
  placeholder: { minHeight: 180, alignItems: 'center', justifyContent: 'center', padding: 16 },
  lightText: { color: '#fff', fontSize: 15, textAlign: 'center' },
  participantName: { color: '#fff', padding: 10, fontSize: 14 },
  localPreview: { width: '65%', alignSelf: 'flex-end' },
});
