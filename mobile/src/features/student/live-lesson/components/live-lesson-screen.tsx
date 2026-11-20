import { Text } from 'react-native';
import { workspaceStyles as ui } from '@/shared/components/ui/workspace-controls';
import { StudentPage } from '../../workspace/components/student-workspace';

export function StudentLiveLessonScreen() {
  return <StudentPage title="Active lesson">
    <Text style={ui.body}>No active lessons.</Text>
  </StudentPage>;
}
