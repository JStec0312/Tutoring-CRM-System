import { useRouter } from 'expo-router';
import { WorkspaceButton } from '@/shared/components/ui/workspace-controls';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';

export function LessonWhiteboard({ lessonId }: LessonWhiteboardProps) {
  const router = useRouter();

  return <WorkspaceButton label="Open whiteboard" onPress={() => {
    router.push({ pathname: '/whiteboard', params: { lessonId } });
  }} />;
}
