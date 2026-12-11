import { apiFetch } from "@/lib/api-client";
import type { KnowledgeDocument } from "@/api/knowledge";

export type MeetingLanguage = "ar" | "en" | "auto";
export type MeetingStatus = {
  enabled: boolean;
  available: boolean;
  englishTranslationAvailable?: boolean;
  engine: string;
  model: string;
  ffmpegAvailable: boolean;
  languages: MeetingLanguage[];
  supportedFormats: string[];
  maxUploadBytes: number;
  maxDurationSeconds: number;
  processingTimeoutSeconds?: number;
  limitations: string[];
  unavailableReasons: string[];
};
export type MeetingTranscript = {
  document: KnowledgeDocument;
  language: string;
  translationTarget?: "en" | null;
  durationSeconds: number;
  segments: { startSeconds: number; endSeconds: number; text: string }[];
  engine: string;
  model: string;
};

export function getMeetingStatus(signal?: AbortSignal) {
  return apiFetch<MeetingStatus>("/api/v1/knowledge/meetings/status", { signal });
}

export function transcribeMeeting(
  collectionId: string,
  input: { file: File; title: string; language: MeetingLanguage; translateToEnglish?: boolean },
  signal?: AbortSignal,
  processingTimeoutSeconds = 600,
) {
  const body = new FormData();
  body.append("file", input.file);
  body.append("title", input.title.trim());
  body.append("language", input.language);
  return apiFetch<MeetingTranscript>(
    `/api/v1/knowledge/collections/${encodeURIComponent(collectionId)}/meetings/transcribe${input.translateToEnglish ? "?translateTo=en" : ""}`,
    {
      method: "POST",
      body,
      signal,
      timeoutMs: Math.min(Math.max(processingTimeoutSeconds + 30, 60), 930) * 1000,
    },
  );
}
