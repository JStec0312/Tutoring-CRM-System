import type { Collaborator, SocketId } from "@excalidraw/excalidraw/types";
import { useCallback, useEffect, useRef, useState } from 'react';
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

  const [collaborators, setCollaborators] = useState(new Map<SocketId, Collaborator>());
  const cursorSender = useRef<{
    move: (x: number, y: number) => void;
    hide: () => void;
  } | null>(null);
  const moveCursor = useCallback((x: number, y: number) => cursorSender.current?.move(x, y), []);
  const hideCursor = useCallback(() => cursorSender.current?.hide(), []);

  const [connectionAttempt, setConnectionAttempt] = useState(0);

  useEffect(() => {
    if (!isAuthenticated) {
      return;
    }

    let disposed = false;

    const connection = createWhiteboardConnection(session);

    let timer: ReturnType<typeof setTimeout> | undefined;
    let latestPoint = { x: 0, y: 0 };
    let cursorVisible = false;

    function clearCursors() {
      clearTimeout(timer);
      timer = undefined;
      cursorVisible = false;
      cursorSender.current = null;
      setCollaborators(new Map());
    }

    const configuredInterval = Number(process.env.EXPO_PUBLIC_WHITEBOARD_CURSOR_INTERVAL_MS);
    let intervalMs = 1000;
    if (Number.isInteger(configuredInterval) && configuredInterval > 0 && configuredInterval <= 2147483647) {
      intervalMs = configuredInterval;
    }

    function move(x: number, y: number) {
      if (!Number.isFinite(x) || !Number.isFinite(y)) return;
      latestPoint = { x, y };
      if (timer !== undefined) return;
      timer = setTimeout(() => {
        timer = undefined;
        cursorVisible = true;
        void connection.send('MoveCursor', latestPoint.x, latestPoint.y).catch(() => {});
      }, intervalMs);
    }

    function hide() {
      clearTimeout(timer);
      timer = undefined;
      if (!cursorVisible) return;
      cursorVisible = false;
      void connection.send('HideCursor').catch(() => {});
    }

    async function joinLesson() {
      if (disposed) {
        return;
      }

      await connection.invoke('JoinLesson', lessonId);
      if (disposed || session.getGeneration() !== generation) {
        return;
      }
      cursorSender.current = { move, hide };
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

      clearCursors();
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
        clearCursors();
        setConnectionStatus('reconnecting');
      }
    });

    connection.onreconnected(() => {
      void joinLesson().catch(handleConnectionFailure);
    });

    connection.onclose(() => {
      if (!disposed) {
        clearCursors();
        setConnectionStatus('error');
      }
    });

    connection.on('WhiteboardUpdated', (update: Omit<LessonWhiteboardResponse, 'canEdit'>) => {
      if (disposed || session.getGeneration() !== generation || update.lessonId !== lessonId) {
        return;
      }
      try {
        const startedAt = Date.now();
        const scene = parseScene(update.sceneJson);
        if (process.env.NODE_ENV === 'development') {
          console.info(`[whiteboard] SignalR received version ${update.version}; parsed in ${Date.now() - startedAt}ms`);
        }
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

    connection.on('CursorMoved', (cursor: { participantId: SocketId; x: number; y: number }) => {
      if (disposed || session.getGeneration() !== generation) return;
      setCollaborators(previous => {
        const next = new Map(previous);
        next.set(cursor.participantId, { pointer: { x: cursor.x, y: cursor.y, tool: 'pointer' } });
        return next;
      });
    });

    connection.on('CursorHidden', (participantId: SocketId) => {
      if (disposed || session.getGeneration() !== generation) return;
      setCollaborators(previous => {
        if (!previous.has(participantId)) return previous;
        const next = new Map(previous);
        next.delete(participantId);
        return next;
      });
    });

    void startConnection();

    return () => {
      disposed = true;
      clearCursors();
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

  const reconnect = useCallback(() => {
    setConnectionAttempt((currentAttempt) => currentAttempt + 1);
  }, []);

  let currentUpdate = latestUpdate;
  if (!isAuthenticated || currentUpdate?.generation !== generation || currentUpdate?.lessonId !== lessonId) {
    currentUpdate = null;
  }

  return {
    connectionStatus,
    reconnect,
    latestUpdate: currentUpdate,
    collaborators, moveCursor, hideCursor,
  };
}
