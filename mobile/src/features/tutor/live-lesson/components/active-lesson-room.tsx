import { useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { WorkspaceButton, WorkspaceCard, workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { TutorPage } from '../../workspace/components/tutor-workspace';

// Static mock-up for the active lesson room. No video, whiteboard or material data is wired up yet.
const tabs = ['Video', 'Whiteboard', 'Materials'] as const;
type Tab = (typeof tabs)[number];

function noop() {
  // Controls are not functional yet.
}

export function ActiveLessonRoom() {
  const [tab, setTab] = useState<Tab>('Video');

  return <TutorPage title="Active lesson" subtitle="Lesson details will appear here once available.">
    <Text style={ui.body}>ACTIVE</Text>
    <View style={ui.row}>
      {tabs.map(name => <WorkspaceButton key={name} label={name} primary={tab === name} onPress={() => setTab(name)} />)}
    </View>
    {tab === 'Video' && <View style={styles.panel}><Text style={ui.body}>Video placeholder</Text></View>}
    {tab === 'Whiteboard' && <View style={styles.panel}><Text style={ui.body}>Whiteboard placeholder</Text></View>}
    {tab === 'Materials' && <WorkspaceCard title="Materials" detail="No materials attached yet." />}
    <View style={ui.row}>
      <WorkspaceButton label="Mic on" disabled onPress={noop} />
      <WorkspaceButton label="Camera off" disabled onPress={noop} />
      <WorkspaceButton label="Share screen" disabled onPress={noop} />
      <WorkspaceButton label="End lesson" disabled onPress={noop} />
    </View>
    <WorkspaceCard title="Participants" detail="No participants yet." />
  </TutorPage>;
}

const styles = StyleSheet.create({
  panel: { minHeight: 160, alignItems: 'center', justifyContent: 'center', backgroundColor: '#f2f2f2', borderColor: '#ccc', borderWidth: 1 },
});
