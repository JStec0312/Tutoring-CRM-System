import { Text } from 'react-native';
import { WorkspaceButton, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { LiveLessonRoom } from '@/shared/lessons/components/live-lesson-room';
import { useCurrentLesson } from '@/shared/lessons/models/use-current-lesson';
import { errorMessage } from '@/shared/models/use-workspace-query';
import { StudentPage, StudentQueryFeedback } from '../../workspace/components/student-workspace';

export function StudentLiveLessonScreen() {
  const current = useCurrentLesson(false);

  return <StudentPage title="Active lesson">
    <StudentQueryFeedback loading={current.isPending}
      error={current.error ? errorMessage(current.error) : undefined}
      reload={() => { void current.refetch(); }} />
    {current.data && <LiveLessonRoom key={current.data.lessonId} lesson={current.data} />}
    {current.isSuccess && !current.data && <>
      <Text style={ui.body}>No active lessons. Your lesson will appear here when your tutor starts it.</Text>
      <WorkspaceButton label="Refresh" onPress={() => { void current.refetch(); }} disabled={current.isFetching} />
    </>}
  </StudentPage>;
}
