// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { LessonWhiteboard } from '@/shared/whiteboard/components/lesson-whiteboard';
import { WhiteboardScreen } from '@/shared/whiteboard/components/whiteboard-screen';

const state = vi.hoisted(() => ({
  push: vi.fn(), back: vi.fn(), alert: vi.fn(),
  prevented: false,
  confirm: undefined as undefined | ((options: { repeat: () => void }) => void),
  onDirtyChange: undefined as undefined | ((dirty: boolean) => Promise<void>),
}));

vi.mock('react-native', async () => ({
  ...await vi.importActual('react-native-web'),
  Platform: { OS: 'android' }, Alert: { alert: state.alert },
}));
vi.mock('react-native-safe-area-context', () => ({ SafeAreaView: ({ children }: React.PropsWithChildren) => <div>{children}</div> }));
vi.mock('expo-router', () => ({
  useRouter: () => ({ push: state.push, back: state.back, canGoBack: () => true }),
  usePreventRemove: (prevented: boolean, confirm: typeof state.confirm) => {
    state.prevented = prevented;
    state.confirm = confirm;
  },
}));
vi.mock('@/shared/whiteboard/components/whiteboard-session', () => ({
  WhiteboardSession: ({ lessonId, onDirtyChange }: { lessonId: string; onDirtyChange: typeof state.onDirtyChange }) => {
    state.onDirtyChange = onDirtyChange;
    return <div>Session: {lessonId}</div>;
  },
}));

beforeEach(() => vi.clearAllMocks());
afterEach(cleanup);

it('opens the shared route with the selected lesson', () => {
  render(<LessonWhiteboard lessonId="lesson-1" />);
  fireEvent.click(screen.getByRole('button', { name: 'Open whiteboard' }));
  expect(state.push).toHaveBeenCalledWith({ pathname: '/whiteboard', params: { lessonId: 'lesson-1' } });
});

it('protects unsaved changes until saving completes or the user explicitly discards them', async () => {
  render(<WhiteboardScreen lessonId="lesson-1" />);
  expect(screen.getByText('Session: lesson-1')).toBeTruthy();
  expect(state.prevented).toBe(false);
  await act(async () => { await state.onDirtyChange!(true); });
  expect(state.prevented).toBe(true);
  const repeat = vi.fn();
  act(() => state.confirm!({ repeat }));
  const buttons = state.alert.mock.calls[0][2];
  expect(buttons[0].text).toBe('Keep editing');
  expect(repeat).not.toHaveBeenCalled();
  await act(async () => { await state.onDirtyChange!(false); });
  expect(state.prevented).toBe(false);
  await act(async () => { await state.onDirtyChange!(true); });
  act(() => { buttons[1].onPress(); });
  expect(state.prevented).toBe(false);
  expect(repeat).toHaveBeenCalledOnce();
});

it('returns through the router without managing the video call', () => {
  render(<WhiteboardScreen lessonId="lesson-1" />);
  fireEvent.click(screen.getByRole('button', { name: 'Back to lesson' }));
  expect(state.back).toHaveBeenCalledOnce();
});
