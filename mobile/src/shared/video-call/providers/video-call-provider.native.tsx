import {
  createContext, useContext, useEffect, useRef, useState,
  type PropsWithChildren,
} from 'react';
import { AudioSession, RoomContext } from '@livekit/react-native';
import { DisconnectReason, Room, RoomEvent } from 'livekit-client';

type JoinCallOptions = {
  lessonId: string;
  serverUrl: string;
  accessToken: string;
};

type CallSession = {
  room: Room;
  cleanup: Promise<void> | null;
};

type VideoCallContextValue = {
  room: Room | null;
  lessonId: string | null;
  isConnecting: boolean;
  errorMessage: string;
  joinCall: (options: JoinCallOptions) => Promise<void>;
  leaveCall: () => Promise<void>;
};

const VideoCallContext = createContext<VideoCallContextValue | undefined>(undefined);

// Audio is global to the app: finish an old stop before a newer start.
let audioSessionQueue: Promise<void> = Promise.resolve();

function queueAudioOperation(operation: () => Promise<void>) {
  const result = audioSessionQueue.then(operation);
  audioSessionQueue = result.catch(() => {});
  return result;
}

function closeSession(session: CallSession) {
  if (!session.cleanup) {
    session.cleanup = queueAudioOperation(async () => {
      try {
        await session.room.disconnect();
      } finally {
        await AudioSession.stopAudioSession();
      }
    });
  }

  return session.cleanup;
}

export function VideoCallProvider({ children }: PropsWithChildren) {
  const sessionRef = useRef<CallSession | null>(null);
  const isMountedRef = useRef(false);
  const [room, setRoom] = useState<Room | null>(null);
  const [lessonId, setLessonId] = useState<string | null>(null);
  const [isConnecting, setIsConnecting] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');

  function clearSession() {
    sessionRef.current = null;
    setRoom(null);
    setLessonId(null);
    setIsConnecting(false);
  }

  async function joinCall(options: JoinCallOptions) {
    if (!isMountedRef.current) {
      throw new Error('The call session is no longer available.');
    }
    if (sessionRef.current) {
      throw new Error('Leave the current call before joining another one.');
    }

    const session: CallSession = {
      room: new Room({ adaptiveStream: { pixelDensity: 'screen' } }),
      cleanup: null,
    };

    sessionRef.current = session;
    setLessonId(options.lessonId);
    setIsConnecting(true);
    setErrorMessage('');

    session.room.on(RoomEvent.Disconnected, (reason?: DisconnectReason) => {
      if (sessionRef.current !== session) {
        return;
      }

      clearSession();
      if (reason !== DisconnectReason.CLIENT_INITIATED) {
        setErrorMessage('The call was disconnected. Return to the lesson and join again to retry.');
      }
      void closeSession(session).catch(() => {
        console.warn('Could not clean up the call audio session.');
      });
    });

    let audioReady = false;
    try {
      await queueAudioOperation(() => AudioSession.startAudioSession());
      audioReady = true;

      if (sessionRef.current !== session) {
        await closeSession(session);
        return;
      }

      await session.room.connect(options.serverUrl, options.accessToken);

      if (sessionRef.current !== session) {
        await closeSession(session);
        return;
      }

      setRoom(session.room);
      setIsConnecting(false);
    } catch (error) {
      if (sessionRef.current === session) {
        clearSession();
        if (audioReady) {
          setErrorMessage('Could not connect to the call. Check the server address and network, then try again.');
        } else {
          setErrorMessage('Could not start the call audio session. Please try joining again.');
        }
      }

      await closeSession(session).catch(() => {
        console.warn('Could not clean up the call audio session.');
      });
      throw error;
    }
  }

  async function leaveCall() {
    const session = sessionRef.current;
    clearSession();
    setErrorMessage('');

    if (session) {
      try {
        await closeSession(session);
      } catch (error) {
        if (isMountedRef.current && !sessionRef.current) {
          setErrorMessage('Could not clean up the call audio session.');
        }
        throw error;
      }
    }
  }

  useEffect(() => {
    isMountedRef.current = true;
    return () => {
      isMountedRef.current = false;
      const session = sessionRef.current;
      sessionRef.current = null;
      if (session) {
        void closeSession(session).catch(() => {
          console.warn('Could not clean up the call audio session.');
        });
      }
    };
  }, []);

  return (
    <VideoCallContext.Provider value={{
      room, lessonId, isConnecting, errorMessage, joinCall, leaveCall,
    }}>
      <RoomContext.Provider value={room ?? undefined}>
        {children}
      </RoomContext.Provider>
    </VideoCallContext.Provider>
  );
}

export function useVideoCall() {
  const context = useContext(VideoCallContext);
  if (!context) {
    throw new Error('useVideoCall must be used inside VideoCallProvider.');
  }
  return context;
}
