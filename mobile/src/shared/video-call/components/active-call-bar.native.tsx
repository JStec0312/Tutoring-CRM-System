import { StyleSheet, Text, View } from 'react-native';
import { useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import { WorkspaceButton, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { useAuth } from '@/shared/session/AuthProvider';
import { getPortalRoute } from '@/shared/session/portal-route';
import { useVideoCall } from '../providers/video-call-provider.native';

export function ActiveCallBar() {
  const router = useRouter();
  const { roles } = useAuth();
  const { lessonId, isConnecting, errorMessage, leaveCall } = useVideoCall();

  if (!lessonId && !errorMessage) {
    return null;
  }

  function returnToCall() {
    const portal = getPortalRoute(roles);
    if (portal === '/tutor') {
      router.navigate('/tutor/live-lesson');
    } else if (portal === '/student') {
      router.navigate('/student/live-lesson');
    }
  }

  function handleLeave() {
    // The provider retains cleanup failures for display in this bar.
    void leaveCall().catch(() => {});
  }

  let status = 'Call in progress';
  if (isConnecting) {
    status = 'Connecting call…';
  }

  return (
    <SafeAreaView edges={['bottom']} style={styles.bar}>
      {!!errorMessage && <Text accessibilityRole="alert" style={ui.error}>{errorMessage}</Text>}
      {lessonId && (
        <View style={ui.row}>
          <Text accessibilityLiveRegion="polite" style={ui.body}>{status}</Text>
          <WorkspaceButton label="Return to call" onPress={returnToCall} />
          <WorkspaceButton label="Leave call" onPress={handleLeave} />
        </View>
      )}
      {!lessonId && <WorkspaceButton label="Dismiss call message" onPress={handleLeave} />}
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  bar: {
    padding: 12,
    borderTopWidth: 1,
    borderTopColor: '#ccc',
    backgroundColor: '#f7f7f7',
    gap: 8,
  },
});
