import { useMutation } from '@tanstack/react-query';
import { Text } from 'react-native';
import { useApi } from '@/shared/api/api-context';
import type { CurrentLesson } from '@/shared/lessons/api/get-current-lesson';
import { LiveLessonRoom } from '@/shared/lessons/components/live-lesson-room';
import { notifyLessonStatusChanged } from '@/shared/lessons/models/lesson-status-events';
import { WorkspaceButton, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { errorMessage } from '@/shared/models/use-workspace-query';
import { TutorPage } from '../../workspace/components/tutor-workspace';
import { endLesson } from '../api/end-lesson';

export function ActiveLessonRoom({ lesson }: { lesson: CurrentLesson }) {
  const api = useApi();
  const end = useMutation({
    mutationFn: () => endLesson(api, lesson.lessonId),
    onSuccess: () => notifyLessonStatusChanged(),
  });

  return <TutorPage title="Active lesson">
    <LiveLessonRoom key={lesson.lessonId} lesson={lesson} actions={<>
      {end.isError && <Text accessibilityRole="alert" style={ui.error}>{errorMessage(end.error)}</Text>}
      <WorkspaceButton label="End lesson" disabled={end.isPending} onPress={() => {
        if (!end.isPending) end.mutate();
      }} />
    </>} />
  </TutorPage>;
}
