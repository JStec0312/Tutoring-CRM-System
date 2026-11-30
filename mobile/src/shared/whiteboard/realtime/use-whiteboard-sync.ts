import { useEffect, useState } from 'react';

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

    void startConnection();

    return () => {
      disposed = true;
      void stopConnection();
    };
  }, [
    session,
    isAuthenticated,
    generation,
    lessonId,
    connectionAttempt,
  ]);

  function reconnect() {
    setConnectionAttempt((currentAttempt) => currentAttempt + 1);
  }

  return {
    connectionStatus,
    reconnect,
  };
}