import { useMutation } from '@tanstack/react-query';
import { Text, View } from 'react-native';

import { useApi } from '@/shared/api/api-context';
import {
  WorkspaceButton,
  workspaceStyles as ui,
} from '@/shared/components/ui/workspace-controls';

import { joinVideoCall } from '../api/join-video-call';
import type { LessonVideoCallProps } from '../models/lesson-video-call-props';
import { CallPresence } from './call-presence';
import { VideoCallRoom } from './video-call-room';
import { useVideoCall } from '../providers/video-call-provider';

export function LessonVideoCall({ lessonId }: LessonVideoCallProps) {
  const api = useApi();

  const {
    room,
    lessonId: activeLessonId,
    isConnecting,
    joinCall,
    leaveCall,
  } = useVideoCall();

  const joinMutation = useMutation({
    mutationFn: async () => {
      const credentials = await joinVideoCall(api, lessonId);

      await joinCall({
        lessonId,
        serverUrl: credentials.serverUrl,
        accessToken: credentials.accessToken,
      });
    },
    retry: false,
    gcTime: 0,
  });

  function handleJoinCall() {
    if (joinMutation.isPending || isConnecting || activeLessonId) {
      return;
    }

    joinMutation.mutate();
  }

  function handleLeaveCall() {
    void leaveCall().catch(() => {});
  }

  // The provider keeps this call alive when the screen is unmounted.
  if (room && activeLessonId === lessonId) {
    return <VideoCallRoom onLeave={handleLeaveCall} />;
  }

  if (activeLessonId && activeLessonId !== lessonId) {
    return (
      <Text style={ui.body}>
        Another lesson call is active. Leave it before joining this lesson.
      </Text>
    );
  }

  const isJoining = joinMutation.isPending || isConnecting;

  return (
    <View style={ui.stack}>
      <CallPresence lessonId={lessonId} />

      <WorkspaceButton
        label="Join call"
        onPress={handleJoinCall}
        disabled={isJoining}
        primary
      />

      {isJoining && (
        <Text style={ui.body} accessibilityLiveRegion="polite">
          Preparing the call…
        </Text>
      )}

      {joinMutation.isError && (
        <Text style={ui.error} accessibilityRole="alert">
          Could not join the call. Please try again.
        </Text>
      )}
    </View>
  );
}