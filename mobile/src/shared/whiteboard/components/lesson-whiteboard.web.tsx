import {
  useId,
  useRef,
  useState,
} from 'react';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';

// eslint-disable-next-line import/no-unresolved -- Metro resolves this conditional CSS export.
import '@excalidraw/excalidraw/index.css';
import './lesson-whiteboard.css';
import { WhiteboardSession } from './whiteboard-session';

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
            <WhiteboardSession key={lessonId} lessonId={lessonId} />
          )}
        </div>
      </dialog>
    </>
  );
}
