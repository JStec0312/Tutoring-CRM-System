import {
  lazy,
  Suspense,
  useId,
  useRef,
  useState,
} from 'react';
import type { LessonWhiteboardProps } from '../types/lesson-whiteboard-props';

// eslint-disable-next-line import/no-unresolved -- Metro resolves this conditional CSS export.
import '@excalidraw/excalidraw/index.css';
import './lesson-whiteboard.css';
import { useLessonWhiteboard } from '../hooks/use-lesson-whiteboard';

const Excalidraw = lazy(async () => {
  const module = await import('@excalidraw/excalidraw');

  return { default: module.Excalidraw };
});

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

  return (
    <div className="lesson-whiteboard-content">
      {query.isRefetchError && (
        <p role="status">
          Could not refresh the whiteboard. Your current drawing is still open.
        </p>
      )}

      <div className="lesson-whiteboard-editor">
        <Suspense fallback={<p>Loading editor…</p>}>
          <Excalidraw
            name={lessonId}
            initialData={{
              ...query.data.scene,
              scrollToContent: true,
            }}
            viewModeEnabled={!query.data.canEdit}
          />
        </Suspense>
      </div>
    </div>
  );
}