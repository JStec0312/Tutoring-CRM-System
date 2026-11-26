import {
  createContext,
  useContext,
  useEffect,
  useRef,
  useState,
  type PropsWithChildren,
} from 'react';
import {
  RoomAudioRenderer,
  RoomContext,
  StartAudio,
} from '@livekit/components-react';
import { Room, RoomEvent } from 'livekit-client';

type JoinCallOptions = {
  lessonId: string;
  serverUrl: string;
  accessToken: string;
};

type VideoCallContextValue = {
  room: Room | null;
  lessonId: string | null;
  isConnecting: boolean;
  joinCall: (options: JoinCallOptions) => Promise<void>;
  leaveCall: () => Promise<void>;
};

const VideoCallContext = createContext<VideoCallContextValue | undefined>(
  undefined,
);

export function VideoCallProvider({ children }: PropsWithChildren) {
  const activeRoomRef = useRef<Room | null>(null);
  const isMountedRef = useRef(false);

  const [room, setRoom] = useState<Room | null>(null);
  const [lessonId, setLessonId] = useState<string | null>(null);
  const [isConnecting, setIsConnecting] = useState(false);

  async function joinCall(options: JoinCallOptions) {
    if (!isMountedRef.current) {
      throw new Error('The call session is no longer available.');
    }

    // Prevent a second connection, including while the first one is starting.
    if (activeRoomRef.current) {
      throw new Error('Leave the current call before joining another one.');
    }

    const nextRoom = new Room();

    activeRoomRef.current = nextRoom;
    setIsConnecting(true);
    setLessonId(options.lessonId);

    nextRoom.on(RoomEvent.Disconnected, () => {
      // An old connection must not clear a newer call.
      if (activeRoomRef.current !== nextRoom) {
        return;
      }

      activeRoomRef.current = null;
      setRoom(null);
      setLessonId(null);
      setIsConnecting(false);
    });

    try {
      await nextRoom.connect(options.serverUrl, options.accessToken);

      // The user may have left while connect() was still running.
      if (activeRoomRef.current !== nextRoom) {
        await nextRoom.disconnect();
        return;
      }

      setRoom(nextRoom);
      setIsConnecting(false);
    } catch (error) {
      if (activeRoomRef.current === nextRoom) {
        activeRoomRef.current = null;
        setRoom(null);
        setLessonId(null);
        setIsConnecting(false);
      }

      await nextRoom.disconnect();
      throw error;
    }
  }

  async function leaveCall() {
    const currentRoom = activeRoomRef.current;

    activeRoomRef.current = null;
    setRoom(null);
    setLessonId(null);
    setIsConnecting(false);

    if (currentRoom) {
      await currentRoom.disconnect();
    }
  }

  useEffect(() => {
    isMountedRef.current = true;

    return () => {
      isMountedRef.current = false;
      // Disconnect when the authenticated app itself is unmounted.
      const currentRoom = activeRoomRef.current;
      activeRoomRef.current = null;

      if (currentRoom) {
        void currentRoom.disconnect();
      }
    };
  }, []);

  return (
    <VideoCallContext.Provider
      value={{
        room,
        lessonId,
        isConnecting,
        joinCall,
        leaveCall,
      }}
    >
      <RoomContext.Provider value={room ?? undefined}>
        {children}

        {room && (
          <>
            <RoomAudioRenderer />
            <StartAudio label="Enable call audio" />
          </>
        )}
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