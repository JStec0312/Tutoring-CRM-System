import { useCallback, useState } from 'react';
import { Alert, Platform, StyleSheet, Text, View } from 'react-native';
import { usePreventRemove, useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import { WorkspaceButton } from '@/shared/components/ui/workspace-controls';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';
import { WhiteboardSession } from './whiteboard-session';

export function  WhiteboardScreen({ lessonId }: LessonWhiteboardProps) {
  const router = useRouter();
  const [dirty, setDirty] = useState(false); // dirty state indicates if there are unsaved changes
  const updateDirty = useCallback(async (value: boolean) => setDirty(value), []);

    // Prevent navigation if there are unsaved changes
  usePreventRemove(dirty, ({ repeat }) => {
    function discard() {
      setDirty(false);
      repeat();
    }
    if (Platform.OS === 'web') {
      if (window.confirm('Leave without saving your whiteboard changes?')) discard();
      return;
    }
    Alert.alert('Unsaved whiteboard', 'Wait for saving to finish or retry Save whiteboard before leaving.', [
      { text: 'Keep editing', style: 'cancel' },
      { text: 'Leave without saving', style: 'destructive', onPress: discard },
    ]);
  });

  function goBack() {
    if (router.canGoBack()) {
      router.back();
    } else {
      router.replace('/');
    }
  }

  return <SafeAreaView style={styles.screen}>
    <View style={styles.header}>
      <Text accessibilityRole="header" style={styles.title}>Lesson whiteboard</Text>
      <WorkspaceButton label="Back to lesson" onPress={goBack} />
    </View>
    <WhiteboardSession lessonId={lessonId} onDirtyChange={updateDirty} />
  </SafeAreaView>;
}

const styles = StyleSheet.create({
  screen: { flex: 1, backgroundColor: '#fff' },
  header: { flexDirection: 'row', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: 8, padding: 12 },
  title: { fontSize: 18, fontWeight: '600', color: '#292929' },
});
