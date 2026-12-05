import { useCallback, useEffect, useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { WorkspaceButton } from '@/shared/components/ui/workspace-controls';
import type { WhiteboardEditorProps } from '../types/whiteboard-editor-props';
import WhiteboardSurface from './whiteboard-surface.dom';

export function WhiteboardEditor(props: WhiteboardEditorProps) {
  const [attempt, setAttempt] = useState(0);
  const [ready, setReady] = useState(false);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (ready) return;
    const timeout = setTimeout(() => setFailed(true), 30_000);
    return () => clearTimeout(timeout);
  }, [attempt, ready]);

  const { onDirtyChange } = props;
  const handleReady = useCallback(async () => {
    await onDirtyChange?.(false);
    setReady(true);
    setFailed(false);
  }, [onDirtyChange]);

  function reload() {
    setReady(false);
    setFailed(false);
    setAttempt(value => value + 1);
  }

  return <View style={styles.editor}>
    {!ready && !failed && <Text style={styles.message}>Loading editor…</Text>}
    {failed && <View style={styles.message}>
      <Text accessibilityRole="alert">The editor stopped responding. Reloading restores the last saved drawing; unsaved changes may be lost.</Text>
      <WorkspaceButton label="Reload saved whiteboard" onPress={reload} />
    </View>}
    <WhiteboardSurface
      {...props}
      key={attempt}
      onReady={handleReady}
      dom={{
        style: styles.editor,
        containerStyle: styles.editor,
        scrollEnabled: false,
        bounces: false,
        automaticallyAdjustContentInsets: false,
        contentInsetAdjustmentBehavior: 'never',
        onContentProcessDidTerminate: () => setFailed(true),
        onRenderProcessGone: () => setFailed(true),
      }}
    />
  </View>;
}

const styles = StyleSheet.create({
  editor: { flex: 1, minHeight: 0, backgroundColor: '#fff' },
  message: { padding: 12, gap: 8, color: '#292929' },
});
