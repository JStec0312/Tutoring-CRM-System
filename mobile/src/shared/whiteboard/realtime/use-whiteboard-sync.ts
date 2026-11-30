import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { parseScene } from '../api/get-lesson-whiteboard';
import type { LessonWhiteboardResponse } from '../types/lesson-whiteboard-response';

import {
  useAuth,
  useSessionManager,
} from '@/shared/session/AuthProvider';

import { createWhiteboardConnection } from './create-whieboard-connection';

type ConnectionStatus =
  | 'connecting'
  | 'connected'
  | 'reconnecting'
  | 'error';

// Hook to manage the synchronization of the lesson whiteboard using SignalR.
// Returns the current connection status and a function to manually trigger reconnection.
export function useLessonWhiteboardSync(lessonId: string) {
  const session = useSessionManager();
  const queryClient = useQueryClient();
  const [latestUpdate, setLatestUpdate] = useState<
    (Omit<LessonWhiteboardResponse, 'canEdit'> & { scene: ReturnType<typeof parseScene>; generation: number }) | null
  >(null);
  const { isAuthenticated } = useAuth();

  const generation = session.getGeneration();

  const [connectionStatus, setConnectionStatus] =
    useState<ConnectionStatus>('connecting');

  const [connectionAttempt, setConnectionAttempt] = useState(0);

  useEffect(() => {
    if (!isAuthenticated) {
      return;
    }

    let disposed = false;

    const connection = createWhiteboardConnection(session);

    async function joinLesson() {
      if (disposed) {
        return;
      }

      await connection.invoke('JoinLesson', lessonId);
      if (disposed || session.getGeneration() !== generation) {
        return;
      }
      // Subscribe before joining, then fetch to recover missed updates.
      await queryClient.invalidateQueries({
        queryKey: ['lessons', 'whiteboard', generation, lessonId],
        exact: true,
      });

      if (!disposed) {
        setConnectionStatus('connected');
      }
    }

    async function stopConnection() {
      try {
        await connection.stop();
      } catch {
        console.warn('Could not stop the whiteboard connection.');
      }
    }

    async function handleConnectionFailure() {
      if (disposed) {
        return;
      }

      setConnectionStatus('error');
      await stopConnection();
    }

    async function startConnection() {
      setConnectionStatus('connecting');

      try {
        await connection.start();
        await joinLesson();
      } catch {
        await handleConnectionFailure();
      }
    }

    connection.onreconnecting(() => {
      if (!disposed) {
        setConnectionStatus('reconnecting');
      }
    });

    connection.onreconnected(() => {
      void joinLesson().catch(handleConnectionFailure);
    });

    connection.onclose(() => {
      if (!disposed) {
        setConnectionStatus('error');
      }
    });

    connection.on('WhiteboardUpdated', (update: Omit<LessonWhiteboardResponse, 'canEdit'>) => {
      if (disposed || session.getGeneration() !== generation || update.lessonId !== lessonId) {
        return;
      }
      try {
        const scene = parseScene(update.sceneJson);
        setLatestUpdate((current) => {
          if (current && current.generation === generation && current.lessonId === lessonId && current.version >= update.version) {
            return current;
          }
          return { ...update, scene, generation };
        });
      } catch {
        void handleConnectionFailure();
      }
    });

    void startConnection();

    return () => {
      disposed = true;
      void stopConnection();
    };
  }, [
    session,
    queryClient,
    isAuthenticated,
    generation,
    lessonId,
    connectionAttempt,
  ]);

  function reconnect() {
    setConnectionAttempt((currentAttempt) => currentAttempt + 1);
  }

  let currentUpdate = latestUpdate;
  if (!isAuthenticated || currentUpdate?.generation !== generation || currentUpdate?.lessonId !== lessonId) {
    currentUpdate = null;
  }

  return {
    connectionStatus,
    reconnect,
    latestUpdate: currentUpdate,
  };
}