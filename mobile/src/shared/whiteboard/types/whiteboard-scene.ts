import { ExcalidrawInitialDataState } from "@excalidraw/excalidraw/types";

export type WhiteboardScene = Pick<
  ExcalidrawInitialDataState,
  'elements' | 'files'
>;