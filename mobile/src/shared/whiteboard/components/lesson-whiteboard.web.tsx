import {
  lazy,
  Suspense,
  useId,
  useRef,
  useState,
} from 'react';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';

import '@excalidraw/excalidraw/index.css';
import './lesson-whiteboard.css';

const Excalidraw = lazy(async () => {
  const module = await import('@excalidraw/excalidraw');

  return { default: module.Excalidraw };
});

export function LessonWhiteboard({lessonId}: LessonWhiteboardProps) {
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
            <Suspense fallback={<p role="status">Loading whiteboard…</p>}>
              <Excalidraw  name={lessonId} />
            </Suspense>
          )}
        </div>
      </dialog>
    </>
  );
}