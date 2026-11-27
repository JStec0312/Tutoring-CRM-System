import { useState, type ReactNode } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import type { CurrentLesson } from '../api/get-current-lesson';
import { WorkspaceCard, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { LessonVideoCall } from '@/shared/video-call/components/lesson-video-call';
import { LessonWhiteboard } from '@/shared/whiteboard/components/lesson-whiteboard';

const sections = ['Video', 'Whiteboard', 'Materials'] as const;
type Section = (typeof sections)[number];

type LiveLessonRoomProps = {
  lesson: CurrentLesson;
  actions?: ReactNode;
};

export function LiveLessonRoom({ lesson, actions }: LiveLessonRoomProps) {
  const [section, setSection] = useState<Section>('Video');
  const tutorName = [lesson.tutorFirstName, lesson.tutorLastName].filter(Boolean).join(' ');

  return <View style={ui.stack}>
    <Text style={ui.body}>ACTIVE</Text>
    <WorkspaceCard title={lesson.subject} detail={`Student: ${lesson.studentDisplayName}`} />
    <ScrollView horizontal contentContainerStyle={styles.sections}>
      {sections.map(name => <Pressable
        key={name}
        accessibilityRole="button"
        accessibilityState={{ selected: section === name }}
        onPress={() => setSection(name)}
        style={[styles.section, section === name && styles.selectedSection]}
      ><Text style={ui.body}>{name}</Text></Pressable>)}
    </ScrollView>
    <View style={[styles.panel, section !== 'Video' && styles.hidden]}>
      <LessonVideoCall lessonId={lesson.lessonId} />
    </View>
    <View style={[styles.panel, section !== 'Whiteboard' && styles.hidden]}>
      <LessonWhiteboard  lessonId={lesson.lessonId}  key={lesson.lessonId} />
    </View>     
    {section === 'Materials' && <WorkspaceCard title="Materials" detail="Lesson materials are not available in this room yet." />}
    <WorkspaceCard title="Lesson participants" detail={`Tutor: ${tutorName || 'Tutor'} · Student: ${lesson.studentDisplayName}`} />
    {actions}
  </View>;
}

const styles = StyleSheet.create({
  sections: { flexDirection: 'row', gap: 8 },
  section: { minHeight: 48, justifyContent: 'center', paddingHorizontal: 16, borderBottomWidth: 3, borderBottomColor: 'transparent' },
  selectedSection: { borderBottomColor: '#292929', backgroundColor: '#e3e3e3' },
  panel: { minHeight: 160, width: '100%', borderColor: '#ccc', borderWidth: 1 },
  hidden: { display: 'none' },
});
