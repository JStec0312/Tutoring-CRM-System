import { useCallback, useEffect, useMemo } from 'react';
import { AppState, Platform, StyleSheet, Text, View } from 'react-native';
import { ApiError } from '@/shared/api/api-error';
import { WorkspaceButton } from '@/shared/components/ui/workspace-controls';
import { useLessonWhiteboard } from '../hooks/use-lesson-whiteboard';
import { useSaveLessonWhiteboard } from '../hooks/se-save-lesson-whiteboard';
import { useLessonWhiteboardSync } from '../realtime/use-whiteboard-sync';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';
import type { SaveLessonWhiteboardRequest } from '../types/save-lesson-whiteboard-request';
import type { WhiteboardSaveResult } from '../types/whiteboard-save-result';
import { WhiteboardEditor } from './whiteboard-editor';

type Props = LessonWhiteboardProps & {
  onDirtyChange?: (dirty: boolean) => Promise<void>;
};

export function WhiteboardSession({ lessonId, onDirtyChange }: Props) {
  const query = useLessonWhiteboard(lessonId); // downloading the whiteboard data for the lesson
  const sync = useLessonWhiteboardSync(lessonId); // setting up real-time synchronization for the whiteboard
  const { mutateAsync } = useSaveLessonWhiteboard(lessonId); // setting up the mutation for saving the whiteboard
  const { moveCursor, hideCursor } = sync; // extracting cursor control functions from the sync object
  const collaborators = useMemo(() => Array.from(sync.collaborators ?? []), [sync.collaborators]); // memoizing the list of collaborators to avoid unnecessary re-renders

  const saveScene = useCallback(async (request: SaveLessonWhiteboardRequest): Promise<WhiteboardSaveResult> => {
    const startedAt = Date.now();
    try {
      const response = await mutateAsync(request);
      if (process.env.NODE_ENV === 'development') {
        console.info(`[whiteboard] PUT version ${response.version} completed in ${Date.now() - startedAt}ms`);
      }
      return { success: true, response };
    } catch (error) {
      if (error instanceof ApiError) {
        return { success: false, status: error.status, code: error.code };
      }
      return { success: false, status: 0, code: 'Whiteboard.SaveFailed' };
    }
  }, [mutateAsync]);

  const { refetch } = query;
  const refreshScene = useCallback(async () => {
    const result = await refetch();
    if (result.error || !result.data) {
      return null;
    }
    return { scene: result.data.scene, version: result.data.version, canEdit: result.data.canEdit };
  }, [refetch]);

  const sendCursor = useCallback(async (x: number, y: number) => {
    moveCursor?.(x, y);
  }, [moveCursor]);

  const clearCursor = useCallback(async () => {
    hideCursor?.();
  }, [hideCursor]);

  const { reconnect } = sync;
  useEffect(() => {
    if (Platform.OS === 'web') return;
    const subscription = AppState.addEventListener('change', state => {
      if (state === 'active') {
        // Rejoin fetches the latest scene, including changes missed in the background.
        reconnect();
      } else {
        hideCursor?.();
      }
    });
    return () => subscription.remove();
  }, [reconnect, hideCursor]);

  if (query.isPending) {
    return <Text style={styles.message}>Loading whiteboard…</Text>;
  }

  if (!query.data) {
    return <View style={styles.message}>
      <Text accessibilityRole="alert">Could not load the whiteboard.</Text>
      <WorkspaceButton label="Try again" disabled={query.isFetching} onPress={() => { void refetch(); }} />
    </View>;
  }

  let serverState = query.data;
  if (sync.latestUpdate && sync.latestUpdate.version > serverState.version) {
    serverState = { ...serverState, ...sync.latestUpdate };
  }

  let connectionMessage = 'Connecting to the whiteboard…';
  if (sync.connectionStatus === 'connected') {
    connectionMessage = 'Connected to the whiteboard.';
  } else if (sync.connectionStatus === 'reconnecting') {
    connectionMessage = 'Connection interrupted. Reconnecting…';
  } else if (sync.connectionStatus === 'error') {
    connectionMessage = 'Could not connect to the whiteboard.';
  }

  return <View style={styles.session}>
    {query.isRefetchError && <Text accessibilityLiveRegion="polite" style={styles.message}>
      Could not refresh the whiteboard. Your current drawing is still open.
    </Text>}
    <Text accessibilityLiveRegion="polite" style={styles.message}>{connectionMessage}</Text>
    {sync.connectionStatus === 'error' && <WorkspaceButton label="Reconnect" onPress={sync.reconnect} />}
    <WhiteboardEditor
      lessonId={lessonId}
      initialScene={serverState.scene}
      initialVersion={serverState.version}
      canEdit={query.data.canEdit}
      collaborators={collaborators}
      saveScene={saveScene}
      refreshScene={refreshScene}
      moveCursor={sendCursor}
      hideCursor={clearCursor}
      onDirtyChange={onDirtyChange}
    />
  </View>;
}

const styles = StyleSheet.create({
  session: { flex: 1, minHeight: 0, minWidth: 0 },
  message: { paddingHorizontal: 12, paddingVertical: 6, color: '#292929' },
});
