import { useEffect, useState } from 'react';
import { AudioSession } from '@livekit/react-native';

// Serialize starts/stops so a late cleanup cannot stop a newly mounted room.
let audioSessionQueue: Promise<void> = Promise.resolve();

export function useNativeAudioSession(enabled = true) {
  const [ready, setReady] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (!enabled) return;
    let active = true;
    audioSessionQueue = audioSessionQueue
      .then(() => AudioSession.startAudioSession())
      .then(() => {
        if (active) setReady(true);
      })
      .catch(() => {
        if (active) setError('Could not start the call audio session. Leave and try again.');
      });

    return () => {
      active = false;
      audioSessionQueue = audioSessionQueue
        .then(() => AudioSession.stopAudioSession())
        .catch(() => {
          console.warn('Could not stop the call audio session.');
        });
    };
  }, [enabled]);

  return { ready, error };
}
