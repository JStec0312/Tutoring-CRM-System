import { ApiClient } from "@/shared/api/api-client";
import { JoinVideoCallResponse } from "../models/join-video-call-response";

export function joinVideoCall(
  api: ApiClient,
  lessonId: string,
  signal?: AbortSignal,
): Promise<JoinVideoCallResponse> {
  return api.post<JoinVideoCallResponse>(
    `/api/lessons/${encodeURIComponent(lessonId)}/video-call/join`,
    undefined,
    { signal },
  );
}