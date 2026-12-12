import { apiFetch } from "@/lib/api-client";
import type { Citation, RetrievalMode } from "@/api/knowledge";

const prefix = "/api/v1/automation";
export type AutomationTask = "retrieve" | "answer" | "summarize" | "extract";
export type WorkflowStep = {
  name: string; task: AutomationTask; prompt: string; collectionId: string;
  documentId?: string | null; usePreviousDocument: boolean; language: "ar" | "en";
  retrievalMode?: RetrievalMode | null;
  nodeId?: string | null; dependsOn?: string[] | null; sourceNodeId?: string | null;
  when?: { nodeId: string; outcome: "completed" | "refused" } | null;
};
export type WorkflowInput = { name: string; steps: WorkflowStep[]; revision?: number };
export type KnowledgeWorkflow = WorkflowInput & { id: string; revision: number; updatedOnUtc: string };
export type WorkflowPreview = {
  workflowId: string; workflowRevision: number; isGraph: boolean; previewFingerprint: string;
  steps: (Omit<WorkflowStep, "name" | "prompt" | "dependsOn"> & {
    ordinal: number; observedDocumentVersion?: number | null; dependsOn: string[];
  })[];
};
export type ReviewedRun = Pick<WorkflowPreview, "workflowId" | "workflowRevision" | "previewFingerprint"> & { idempotencyKey: string };
export type StepResult = {
  ordinal: number; name: string; task: AutomationTask; status: string; errorCode: string | null;
  answer: string; citations: Citation[]; accessRevoked: boolean; conversationId: string | null;
  nodeId?: string | null; requiresReconciliation?: boolean;
};
export type WorkflowRun = {
  id: string; workflowId: string; workflowName: string; workflowRevision: number; status: string;
  startedOnUtc: string; completedOnUtc: string | null; steps: StepResult[]; requiresReconciliation?: boolean;
};
export type Source = { id: string; label: string };
export type ConnectorInput = { name: string; sourceId: string; collectionId: string; revision?: number };
export type Connector = ConnectorInput & { id: string; revision: number; lastSyncedOnUtc: string | null; lastStatus: string };
export type ConnectorSync = {
  id: string; connectorId: string; status: string; startedOnUtc: string; completedOnUtc: string | null;
  imported: number; updated: number; unchanged: number; missing: number; errorCode: string | null; failedRelativePath?: string | null;
};

export const listWorkflows = (signal?: AbortSignal) => apiFetch<KnowledgeWorkflow[]>(`${prefix}/workflows`, { signal });
export const saveWorkflow = (id: string | undefined, input: WorkflowInput) => apiFetch<KnowledgeWorkflow>(`${prefix}/workflows${id ? `/${encodeURIComponent(id)}` : ""}`, { method: id ? "PUT" : "POST", body: JSON.stringify({ name: input.name, steps: input.steps, revision: input.revision }) });
export const deleteWorkflow = (id: string) => apiFetch<void>(`${prefix}/workflows/${encodeURIComponent(id)}`, { method: "DELETE" });
export const previewWorkflow = (id: string, signal: AbortSignal) =>
  apiFetch<WorkflowPreview>(`${prefix}/workflows/${encodeURIComponent(id)}/preview`, { signal });
export const runWorkflow = ({ workflowId, workflowRevision, idempotencyKey }: ReviewedRun) =>
  apiFetch<WorkflowRun>(`${prefix}/workflows/${encodeURIComponent(workflowId)}/runs?expectedRevision=${workflowRevision}`, {
    method: "POST", headers: { "Idempotency-Key": idempotencyKey }, timeoutMs: 630_000,
  });
export const listWorkflowRuns = (id: string, signal?: AbortSignal) => apiFetch<WorkflowRun[]>(`${prefix}/workflows/${encodeURIComponent(id)}/runs`, { signal });
export const readWorkflowRun = (id: string, signal?: AbortSignal) => apiFetch<WorkflowRun>(`${prefix}/runs/${encodeURIComponent(id)}`, { signal });
export const cancelWorkflowRun = (id: string) => apiFetch<void>(`${prefix}/runs/${encodeURIComponent(id)}/cancel`, { method: "POST" });
export const listSources = (signal?: AbortSignal) => apiFetch<Source[]>(`${prefix}/sources`, { signal });
export const listConnectors = (signal?: AbortSignal) => apiFetch<Connector[]>(`${prefix}/connectors`, { signal });
export const saveConnector = (id: string | undefined, input: ConnectorInput) => apiFetch<Connector>(`${prefix}/connectors${id ? `/${encodeURIComponent(id)}` : ""}`, { method: id ? "PUT" : "POST", body: JSON.stringify({ name: input.name, sourceId: input.sourceId, collectionId: input.collectionId, revision: input.revision }) });
export const deleteConnector = (id: string) => apiFetch<void>(`${prefix}/connectors/${encodeURIComponent(id)}`, { method: "DELETE" });
export const syncConnector = (id: string) => apiFetch<ConnectorSync>(`${prefix}/connectors/${encodeURIComponent(id)}/sync`, { method: "POST", timeoutMs: 630_000 });
export const listConnectorSyncs = (id: string, signal?: AbortSignal) => apiFetch<ConnectorSync[]>(`${prefix}/connectors/${encodeURIComponent(id)}/syncs`, { signal });
