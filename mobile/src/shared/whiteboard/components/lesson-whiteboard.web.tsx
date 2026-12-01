import {
  useId,
  useRef,
  useState,
} from 'react';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';

// eslint-disable-next-line import/no-unresolved -- Metro resolves this conditional CSS export.
import '@excalidraw/excalidraw/index.css';
import './lesson-whiteboard.css';
import { useLessonWhiteboard } from '../hooks/use-lesson-whiteboard';
import { useLessonWhiteboardSync } from '../realtime/use-whiteboard-sync';
import { WhiteboardEditor } from './whiteboard-editor';

export function LessonWhiteboard({ lessonId }: LessonWhiteboardProps) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  const [hasOpened, setHasOpened] = useState(false);

  function openWhiteboard() {
    setHasOpened(true);
    dialogRef.current?.showModal();
  }

  let buttonLabel = 'Open whiteboard';

  if (hasOpened) {
    buttonLabel = 'Return to whiteboard';
  }

  return (
    <>
      <button
        type="button"
        className="lesson-whiteboard-button"
        onClick={openWhiteboard}
      >
        {buttonLabel}
      </button>

      <dialog
        ref={dialogRef}
        className="lesson-whiteboard-dialog"
        aria-labelledby={titleId}
      >
        <header className="lesson-whiteboard-header">
          <h1 id={titleId}>Lesson whiteboard</h1>

          <form method="dialog">
            <button
              type="submit"
              className="lesson-whiteboard-button"
              autoFocus
            >
              Minimize
            </button>
          </form>
        </header>

        <div className="lesson-whiteboard-canvas">
          {hasOpened && (
            <WhiteboardContent key={lessonId} lessonId={lessonId} />
          )}
        </div>
      </dialog>
    </>
  );
}

function WhiteboardContent({ lessonId }: LessonWhiteboardProps) {
  const query = useLessonWhiteboard(lessonId);
  const { connectionStatus, reconnect, latestUpdate, collaborators, moveCursor, hideCursor } = useLessonWhiteboardSync(lessonId);

  if (query.isPending) {
    return <p>Loading whiteboard…</p>;
  }

  if (!query.data) {
    return (
      <div>
        <p role="alert">Could not load the whiteboard.</p>

        <button
          type="button"
          className="lesson-whiteboard-button"
          disabled={query.isFetching}
          onClick={() => {
            void query.refetch();
          }}
        >
          Try again
        </button>
      </div>
    );
  }

  let serverState = query.data;
  if (latestUpdate && latestUpdate.version > serverState.version) {
    serverState = { ...serverState, ...latestUpdate };
  }

  async function refreshScene() {
    const result = await query.refetch();
    if (result.error || !result.data) {
      throw result.error ?? new Error('Could not refresh the whiteboard.');
    }
    return result.data;
  }

  return (
    <div className="lesson-whiteboard-content">
      {query.isRefetchError && (
        <p role="status">
          Could not refresh the whiteboard. Your current drawing is still open.
        </p>
      )}

      <p role="status">
        {connectionStatus === 'connecting' && 'Connecting to the whiteboard…'}
        {connectionStatus === 'connected' && 'Connected to the whiteboard.'}
        {connectionStatus === 'reconnecting' &&
          'Connection interrupted. Reconnecting…'}
      </p>

      {connectionStatus === 'error' && (
        <div>
          <p role="alert">Could not connect to the whiteboard.</p>
          <button
            type="button"
            className="lesson-whiteboard-button"
            onClick={reconnect}
          >
            Reconnect
          </button>
        </div>
      )}

      <div className="lesson-whiteboard-editor">
        <WhiteboardEditor
          lessonId={lessonId}
          collaborators={collaborators}
          moveCursor={moveCursor}
          hideCursor={hideCursor}
          initialScene={serverState.scene}
          initialVersion={serverState.version}
          refreshScene={refreshScene}
          canEdit={query.data.canEdit}
        />
      </div>
    </div>
  );
}