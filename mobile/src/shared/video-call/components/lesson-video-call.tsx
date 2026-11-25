import { useMutation } from '@tanstack/react-query';
import { Text, View } from 'react-native';
import { useApi } from '@/shared/api/api-context';
import {
  WorkspaceButton,
  workspaceStyles as ui,
} from '@/shared/components/ui/workspace-controls';
import { joinVideoCall } from '../api/join-video-call';
import type { LessonVideoCallProps } from '../models/lesson-video-call-props';
import { VideoCallRoom } from './video-call-room';
import { CallPresence } from './call-presence';



export function LessonVideoCall({ lessonId }: LessonVideoCallProps) {
  const api = useApi();

  const joinCall = useMutation({
    mutationFn: () => joinVideoCall(api, lessonId),
    retry: false,
    gcTime: 0,
  });

  function handleJoinCall() {
    if (joinCall.isPending || joinCall.isSuccess) {
      return;
    }

    joinCall.mutate();
  }

  function handleLeaveCall() {
    joinCall.reset();
  }

      if (joinCall.isSuccess) {
        return (
          <VideoCallRoom
            serverUrl={joinCall.data.serverUrl}
            accessToken={joinCall.data.accessToken}
            onLeave={handleLeaveCall}
          />
        );
      }
  return (
    <View style={ui.stack}>
      <CallPresence lessonId={lessonId} />
      <WorkspaceButton
        label="Join call"
        onPress={handleJoinCall}
        disabled={joinCall.isPending}
        primary
      />

      {joinCall.isPending && (
        <Text
          style={ui.body}
          accessibilityLiveRegion="polite"
        >
          Preparing the call…
        </Text>
      )}

      {joinCall.isError && (
        <Text
          style={ui.error}
          accessibilityRole="alert"
        >
          Could not prepare the call. Please try again.
        </Text>
      )}
    </View>
  );
}