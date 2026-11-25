import { Text } from 'react-native';
import { workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { useVideoCallPresence } from '../models/use-video-call-presence';

export function CallPresence({ lessonId }: { lessonId: string }) {
  const presence = useVideoCallPresence(lessonId);
  let message = 'Checking who is in the call…';
  if (presence.isError) message = 'Could not check whether someone is waiting. You can still join the call.';
  else if (presence.isSuccess) {
    if (presence.data.isSomeoneWaiting) message = 'The other participant is already in the call and waiting for you.';
    else message = 'No one else has joined the call yet.';
  }
  return <Text accessibilityLiveRegion="polite" style={ui.body}>{message}</Text>;
}
