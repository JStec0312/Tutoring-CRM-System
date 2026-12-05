import { useLocalSearchParams } from 'expo-router';
import { Text } from 'react-native';
import { WhiteboardScreen } from '@/shared/whiteboard/components/whiteboard-screen';

export default function WhiteboardRoute() {
  const { lessonId } = useLocalSearchParams<{ lessonId?: string | string[] }>();
  if (typeof lessonId !== 'string' || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(lessonId)) {
    return <Text accessibilityRole="alert">Invalid lesson.</Text>;
  }
  return <WhiteboardScreen key={lessonId} lessonId={lessonId} />;
}
