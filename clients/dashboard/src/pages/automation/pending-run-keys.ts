import { useMemo } from "react";
import type { ReviewedRun, WorkflowPreview } from "@/api/automation";

export type ReviewedPreview = Pick<WorkflowPreview, "workflowId" | "workflowRevision" | "previewFingerprint">;
type PendingRun = [workflowId: string, fingerprint: string, nonce: string, createdAt: number];

const maxPendingRuns = 20;
const pendingRunLifetimeMs = 24 * 60 * 60 * 1000;

// The tab keeps only request identity. An explicit confirmation is required after navigation or reload.
export function usePendingRunKeys(tenant?: string, actor?: string) {
  const storageKey = tenant && actor ? `ghaylai.automation.pending-runs.${JSON.stringify([tenant, actor])}` : null;
  return useMemo(() => createScopedRunKeys(storageKey), [storageKey]);
}

function createScopedRunKeys(storageKey: string | null) {
  // Late completions retain their original scope and cannot mutate a subsequent account's fallback.
  let fallback: PendingRun[] = [];
  let storageUnavailable = false;

  function read() {
    if (!storageKey) return [];
    let entries: unknown = fallback;
    if (!storageUnavailable) {
      try {
        const raw = sessionStorage.getItem(storageKey);
        if (raw && raw.length <= 12_000) entries = JSON.parse(raw) as unknown;
      } catch { storageUnavailable = true; }
    }
    const now = Date.now();
    return Array.isArray(entries) ? entries.slice(0, maxPendingRuns).filter((entry: unknown): entry is PendingRun =>
      Array.isArray(entry) && entry.length === 4 && typeof entry[0] === "string" && entry[0].length <= 64 &&
      typeof entry[1] === "string" && /^[0-9a-f]{64}$/.test(entry[1]) &&
      typeof entry[2] === "string" && /^[0-9a-f-]{36}$/.test(entry[2]) &&
      typeof entry[3] === "number" && entry[3] <= now && entry[3] > now - pendingRunLifetimeMs) : [];
  }

  function write(entries: PendingRun[]) {
    if (!storageKey) return;
    fallback = entries;
    if (storageUnavailable) return;
    try {
      if (entries.length) sessionStorage.setItem(storageKey, JSON.stringify(entries));
      else sessionStorage.removeItem(storageKey);
    } catch { storageUnavailable = true; }
  }

  return {
    begin(plan: ReviewedPreview): ReviewedRun {
      const entries = read();
      const existing = entries.find(entry => entry[0] === plan.workflowId && entry[1] === plan.previewFingerprint);
      const current: PendingRun = existing ?? [plan.workflowId, plan.previewFingerprint, crypto.randomUUID(), Date.now()];
      write([current, ...entries.filter(entry => entry !== existing)].slice(0, maxPendingRuns));
      return { ...plan, idempotencyKey: `${current[1]}.${current[2]}` };
    },
    finish(run: ReviewedRun) {
      write(read().filter(entry => entry[0] !== run.workflowId || `${entry[1]}.${entry[2]}` !== run.idempotencyKey));
    },
  };
}
