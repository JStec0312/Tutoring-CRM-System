import { useEffect } from 'react';
import { Text, View } from 'react-native';
import { WorkspaceButton, WorkspaceCard, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { QueryFeedback, TutorPage } from '../../workspace/components/tutor-workspace';
import { useTutorQuery } from '../../workspace/models/use-tutor-query';
import { lessonTime, shortDate } from '../../workspace/models/workspace-format';
import { useApi } from '@/shared/api/api-context';
import { useWorkspaceMutation } from '@/shared/models/use-workspace-mutation';
import { getNextLessons } from '../api/get-next-lessons';
import { startLesson } from '../api/start-lesson';
import { notifyLessonStatusChanged } from '@/shared/lessons/models/lesson-status-events';
import { useActiveLesson } from '@/shared/lessons/models/use-active-lesson';
import { ActiveLessonRoom } from './active-lesson-room';

export function TutorLiveLessonScreen() {
  const api = useApi();
  const active = useActiveLesson(true);
  const query = useTutorQuery(getNextLessons);
  const start = useWorkspaceMutation();

  const { reload } = query;

  // The upcoming list was loaded before the lesson started or ended, so refresh it when the active state changes.
  useEffect(() => {
    reload();
  }, [active, reload]);

  function handleStart(lessonId: string) {
    void start.run(async () => {
      await startLesson(api, lessonId);
      notifyLessonStatusChanged();
    });
  }

  if (active) return <ActiveLessonRoom />;

  return <TutorPage title="Active lesson" subtitle="Your next lessons">
    <QueryFeedback {...query} />
    {!!start.error && <Text accessibilityRole="alert" style={ui.error}>{start.error}</Text>}
    {query.data?.length === 0 && <Text style={ui.body}>No upcoming lessons.</Text>}
    {query.data?.map(lesson => <View key={lesson.lessonId} style={ui.stack}>
      <WorkspaceCard title={`${shortDate(lesson.startsAtUtc)} · ${lessonTime(lesson)} · ${lesson.studentDisplayName}`}
        detail={lesson.subject} />
      <WorkspaceButton primary label="Start a lesson" disabled={start.busy}
        accessibilityLabel={`Start a lesson with ${lesson.studentDisplayName}`}
        onPress={() => handleStart(lesson.lessonId)} />
    </View>)}
  </TutorPage>;
}
