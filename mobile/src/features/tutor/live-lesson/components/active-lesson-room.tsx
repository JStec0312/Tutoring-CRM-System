import { useCallback, useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { LessonVideoCall } from '@/shared/video-call/components/lesson-video-call';
import { useApi } from '@/shared/api/api-context';
import type { ApiClient } from '@/shared/api/api-client';
import { WorkspaceButton, WorkspaceCard, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { useWorkspaceMutation } from '@/shared/models/use-workspace-mutation';
import { getCurrentLesson } from '@/shared/lessons/api/get-current-lesson';
import { notifyLessonStatusChanged } from '@/shared/lessons/models/lesson-status-events';
import { QueryFeedback, TutorPage } from '../../workspace/components/tutor-workspace';
import { useTutorQuery } from '../../workspace/models/use-tutor-query';
import { endLesson } from '../api/end-lesson';

// Video, whiteboard and material data is not wired up yet; only the lesson lifecycle is functional.
const tabs = ['Video', 'Whiteboard', 'Materials'] as const;
type Tab = (typeof tabs)[number];

function noop() {
  // Controls are not functional yet.
}

const loadCurrentLesson = (api: ApiClient, signal: AbortSignal) => getCurrentLesson(api, true, signal);

export function ActiveLessonRoom() {
  const [tab, setTab] = useState<Tab>('Video');
  const api = useApi();
  const query = useTutorQuery(loadCurrentLesson);
  const end = useWorkspaceMutation();
  const lessonId = query.data?.lessonId;

  const handleEnd = useCallback(() => {
    if (!lessonId) return;
    void end.run(async () => {
      await endLesson(api, lessonId);
      notifyLessonStatusChanged();
    });
  }, [api, end, lessonId]);

  return <TutorPage title="Active lesson" subtitle="Lesson details will appear here once available.">
    <Text style={ui.body}>ACTIVE</Text>
    <QueryFeedback {...query} />

    <View style={ui.row}>
      {tabs.map(name => <WorkspaceButton key={name} label={name} primary={tab === name} onPress={() => setTab(name)} />)}
    </View>
    {lessonId && (
      <View style={[styles.panel, tab !== 'Video' && styles.hidden]}>
        <LessonVideoCall
          key={lessonId}
          lessonId={lessonId}
        />
      </View>
    )}  
    {tab === 'Whiteboard' && <View style={styles.panel}><Text style={ui.body}>Whiteboard placeholder</Text></View>}
    {tab === 'Materials' && <WorkspaceCard title="Materials" detail="No materials attached yet." />}
    {!!end.error && <Text accessibilityRole="alert" style={ui.error}>{end.error}</Text>}
    <View style={ui.row}>
      <WorkspaceButton label="Mic on" disabled onPress={noop} />
      <WorkspaceButton label="Camera off" disabled onPress={noop} />
      <WorkspaceButton label="Share screen" disabled onPress={noop} />
      <WorkspaceButton label="End lesson" disabled={!lessonId || end.busy} onPress={handleEnd} />
    </View>
    <WorkspaceCard title="Participants" detail="No participants yet." />
  </TutorPage>;
}

const styles = StyleSheet.create({
  panel: { minHeight: 160, alignItems: 'center', justifyContent: 'center', backgroundColor: '#f2f2f2', borderColor: '#ccc', borderWidth: 1 },
  hidden: { display: 'none' },
});
