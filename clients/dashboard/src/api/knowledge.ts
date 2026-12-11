import { apiFetch } from "@/lib/api-client";

const prefix = "/api/v1/knowledge";

export type KnowledgeTask = "answer" | "summarize" | "extract";
export type RetrievalMode = "lexical" | "semantic" | "hybrid";
export type CollectionInput = {
  name: string;
  description?: string;
  visibility: "private" | "tenant";
  allowedUserIds: string[];
};
export type KnowledgeCollection = CollectionInput & {
  id: string;
  ownerId: string;
  canManage: boolean;
  documentCount: number;
  revision: number;
};
export type KnowledgeDocument = {
  id: string;
  collectionId: string;
  title: string;
  fileName: string;
  contentType: string;
  version: number;
  status: string;
  chunkCount: number;
  createdOnUtc: string;
};
export type DocumentSection = {
  chunkId: string;
  text: string;
  pageNumber: number | null;
  section: string;
  ordinal: number;
};
export type DocumentDetail = KnowledgeDocument & {
  sections: DocumentSection[];
};
export type Citation = {
  number: number;
  documentId: string;
  documentVersion: number;
  title: string;
  fileName: string;
  chunkId: string;
  pageNumber: number | null;
  section: string;
  quote: string;
  score: number;
  sourceUrl: string;
};
export type KnowledgeStatus = {
  retrievalMode: string;
  generationProvider: string;
  model: string;
  modelAvailable: boolean;
  embeddingModel?: string | null;
  embeddingAvailable?: boolean | null;
  supportedFormats: string[];
  maxUploadBytes: number;
  limitations: string[];
  ocr?: {
    enabled: boolean;
    imagesAvailable: boolean;
    scannedPdfAvailable: boolean;
    languages: string[];
    reason?: string | null;
  };
};
export type KnowledgeAnswer = {
  answer: string;
  refused: boolean;
  reason: "no_evidence" | "unsupported_answer" | "access_changed" | null;
  citations: Citation[];
  conversationId: string;
  model: string;
  generationMode: "local-model" | "refusal";
  retrievalMode: string;
};
export type ConversationSummary = {
  id: string;
  title: string;
  collectionId: string | null;
  updatedOnUtc: string;
};
export type ConversationMessage = {
  id: string;
  question: string;
  answer: string;
  task: KnowledgeTask;
  createdOnUtc: string;
  citations: Citation[];
  accessRevoked: boolean;
};
export type ConversationDetail = {
  id: string;
  title: string;
  collectionId: string | null;
  messages: ConversationMessage[];
};

export function getKnowledgeStatus(signal?: AbortSignal) {
  return apiFetch<KnowledgeStatus>(`${prefix}/status`, { signal });
}
export function getCollections(signal?: AbortSignal) {
  return apiFetch<KnowledgeCollection[]>(`${prefix}/collections`, { signal });
}
export function createCollection(input: CollectionInput) {
  return apiFetch<KnowledgeCollection>(`${prefix}/collections`, {
    method: "POST",
    body: JSON.stringify(input),
  });
}
export function updateCollection(
  id: string,
  input: CollectionInput & { revision: number },
) {
  return apiFetch<KnowledgeCollection>(
    `${prefix}/collections/${encodeURIComponent(id)}`,
    { method: "PUT", body: JSON.stringify(input) },
  );
}
export function deleteCollection(id: string) {
  return apiFetch<void>(`${prefix}/collections/${encodeURIComponent(id)}`, {
    method: "DELETE",
  });
}
export function getDocuments(collectionId: string, signal?: AbortSignal) {
  return apiFetch<KnowledgeDocument[]>(
    `${prefix}/collections/${encodeURIComponent(collectionId)}/documents`,
    { signal },
  );
}
export function getDocument(
  id: string,
  signal?: AbortSignal,
  version?: number,
) {
  return apiFetch<DocumentDetail>(
    `${prefix}/documents/${encodeURIComponent(id)}${version === undefined ? "" : `?version=${version}`}`,
    { signal },
  );
}
export function uploadKnowledgeDocument(
  collectionId: string,
  file: File,
  title: string,
  replacement?: { documentId: string; expectedVersion: number },
) {
  const body = new FormData();
  body.append("file", file);
  if (title.trim()) body.append("title", title.trim());
  if (replacement) {
    body.append("documentId", replacement.documentId);
    body.append("expectedVersion", String(replacement.expectedVersion));
  }
  return apiFetch<KnowledgeDocument>(
    `${prefix}/collections/${encodeURIComponent(collectionId)}/documents/upload`,
    { method: "POST", body, timeoutMs: 150_000 },
  );
}
export function addKnowledgeText(
  collectionId: string,
  input: { title: string; text: string; documentId?: string; expectedVersion?: number },
) {
  return apiFetch<KnowledgeDocument>(
    `${prefix}/collections/${encodeURIComponent(collectionId)}/documents/text`,
    { method: "POST", body: JSON.stringify(input), timeoutMs: 120_000 },
  );
}
export function deleteKnowledgeDocument(id: string) {
  return apiFetch<void>(`${prefix}/documents/${encodeURIComponent(id)}`, {
    method: "DELETE",
  });
}
export type SourceReviewAction = "submit" | "approve" | "reject" | "withdraw" | "revoke";
export type SourceReview = {
  version: number;
  status: "unsubmitted" | "pending" | "approved" | "rejected" | "withdrawn";
  isOwner: boolean;
  isDirectActor: boolean;
};
function sourceReviewPath(id: string, version: number) {
  return `${prefix}/documents/${encodeURIComponent(id)}/versions/${version}/review`;
}
export function getSourceReview(id: string, version: number, signal: AbortSignal) {
  return apiFetch<SourceReview>(sourceReviewPath(id, version), { signal });
}
export function changeSourceReview(id: string, version: number, action: SourceReviewAction) {
  const path = sourceReviewPath(id, version);
  if (action === "submit" || action === "withdraw")
    return apiFetch<SourceReview>(`${path}/${action}`, { method: "POST" });
  return apiFetch<SourceReview>(`${path}/decision`, {
    method: "POST", body: JSON.stringify({ decision: action }),
  });
}
export function searchKnowledge(
  input: { query: string; collectionId?: string; limit?: number; mode?: RetrievalMode },
  signal?: AbortSignal,
) {
  return apiFetch<Citation[]>(`${prefix}/search`, {
    method: "POST",
    body: JSON.stringify(input),
    signal,
    timeoutMs: 180_000,
  });
}
export function askKnowledge(
  input: {
    question: string;
    collectionId?: string;
    documentId?: string;
    conversationId?: string;
    task: KnowledgeTask;
    language: "ar" | "en";
    retrievalMode?: RetrievalMode;
  },
  signal?: AbortSignal,
) {
  return apiFetch<KnowledgeAnswer>(`${prefix}/ask`, {
    method: "POST",
    body: JSON.stringify(input),
    timeoutMs: 180_000,
    signal,
  });
}
export function getConversations(signal?: AbortSignal) {
  return apiFetch<ConversationSummary[]>(`${prefix}/conversations`, { signal });
}
export function getConversation(id: string, signal?: AbortSignal) {
  return apiFetch<ConversationDetail>(
    `${prefix}/conversations/${encodeURIComponent(id)}`,
    { signal },
  );
}
