import { lazy, Suspense, useRef, useState } from "react";
import type { WhiteboardEditorProps } from "../types/whiteboard-editor-props";
import type { ExcalidrawImperativeAPI } from "@excalidraw/excalidraw/types";
import { useSaveLessonWhiteboard } from "../hooks/se-save-lesson-whiteboard";
import { ApiError } from "@/shared/api/api-error";

const Excalidraw = lazy(async () => {
  const module = await import('@excalidraw/excalidraw');

  return { default: module.Excalidraw };
});

export function WhiteboardEditor({
  lessonId,
  initialScene,
  initialVersion,
  canEdit,
}: WhiteboardEditorProps) {
  const [scene] = useState(initialScene);
  const [editorApi, setEditorApi] =
    useState<ExcalidrawImperativeAPI | null>(null);

  const versionRef = useRef(initialVersion);
  const savingRef = useRef(false);
  const save = useSaveLessonWhiteboard(lessonId);

  const hasConflict =
    save.error instanceof ApiError &&
    save.error.status === 409;

  const isReadOnlyError =
    save.error instanceof ApiError &&
    save.error.code === 'Lessons.WhiteboardReadOnly';

  function handleSave() {
    if (
      !editorApi ||
      !canEdit ||
      savingRef.current ||
      hasConflict ||
      isReadOnlyError
    ) {
      return;
    }

    const sceneJson = JSON.stringify({
      elements: editorApi.getSceneElementsIncludingDeleted(),
      files: editorApi.getFiles(),
    });

    savingRef.current = true;

    save.mutate(
      {
        sceneJson,
        expectedVersion: versionRef.current,
      },
      {
        onSuccess: (response) => {
          versionRef.current = response.version;
        },
        onSettled: () => {
          savingRef.current = false;
        },
      },
    );
  }

  let saveLabel = 'Save whiteboard';

  if (save.isPending) {
    saveLabel = 'Saving…';
  }

  let errorMessage = '';

  if (save.isError) {
    errorMessage =
      'Could not save the whiteboard. Your local drawing is still open.';

    if (hasConflict) {
      errorMessage =
        'The whiteboard changed on the server. Your local drawing is preserved. Resolve the conflict before saving again.';
    } else if (isReadOnlyError) {
      errorMessage =
        'The lesson has ended. The whiteboard can no longer be saved.';
    }
  }

  return (
    <div className="lesson-whiteboard-content">
      <div className="lesson-whiteboard-actions">
        <button
          type="button"
          className="lesson-whiteboard-button"
          disabled={
            !editorApi ||
            !canEdit ||
            save.isPending ||
            hasConflict ||
            isReadOnlyError
          }
          onClick={handleSave}
        >
          {saveLabel}
        </button>

        <span role="status">
          {save.isSuccess && 'Last save completed.'}
        </span>

        {!canEdit && <span>Read-only whiteboard.</span>}
      </div>

      {errorMessage && <p role="alert">{errorMessage}</p>}

      <div className="lesson-whiteboard-editor">
        <Suspense fallback={<p>Loading editor…</p>}>
          <Excalidraw
            name={lessonId}
            excalidrawAPI={setEditorApi}
            initialData={{
              ...scene,
              scrollToContent: true,
            }}
            viewModeEnabled={!canEdit || isReadOnlyError}
          />
        </Suspense>
      </div>
    </div>
  );
}