import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Play } from "lucide-react";
import { previewWorkflow, type KnowledgeWorkflow, type ReviewedRun, type WorkflowPreview, type WorkflowRun } from "@/api/automation";
import { Button } from "@/components/ui/button";
import { Dialog, DialogBody, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from "@/components/ui/dialog";

import type { ReviewedPreview, usePendingRunKeys } from "./pending-run-keys";

type Props = {
  workflow: KnowledgeWorkflow;
  collections: readonly { id: string; name: string }[];
  queryRoot: readonly unknown[];
  disabled: boolean;
  pendingRuns: ReturnType<typeof usePendingRunKeys>;
  confirm: (run: ReviewedRun) => Promise<WorkflowRun>;
  refresh: () => void;
};

// Only join local display names to a complete plan for the same saved revision.
function matches(workflow: KnowledgeWorkflow, plan: WorkflowPreview) {
  if (!plan || plan.workflowId !== workflow.id || plan.workflowRevision !== workflow.revision ||
      !Number.isSafeInteger(plan.workflowRevision) || plan.workflowRevision < 1 ||
      typeof plan.previewFingerprint !== "string" || !/^[0-9a-f]{64}$/.test(plan.previewFingerprint) ||
      !Array.isArray(plan.steps) || !plan.steps.length || plan.steps.length !== workflow.steps.length ||
      plan.isGraph !== workflow.steps.some(step => !!step.nodeId)) return false;
  const seen = new Set<number>();
  return plan.steps.every((step, index) => {
    if (!step || !Number.isInteger(step.ordinal) || seen.has(step.ordinal) || (!plan.isGraph && step.ordinal !== index)) return false;
    seen.add(step.ordinal);
    const saved = workflow.steps[step.ordinal];
    return !!saved && saved.task === step.task && saved.collectionId === step.collectionId &&
      saved.language === step.language && saved.usePreviousDocument === step.usePreviousDocument &&
      (saved.retrievalMode ?? null) === (step.retrievalMode ?? null) &&
      (saved.nodeId ?? null) === (step.nodeId ?? null) && (saved.documentId ?? null) === (step.documentId ?? null) &&
      (!step.documentId || (Number.isInteger(step.observedDocumentVersion) && (step.observedDocumentVersion ?? 0) > 0)) &&
      (saved.sourceNodeId ?? null) === (step.sourceNodeId ?? null) &&
      saved.when?.nodeId === step.when?.nodeId && saved.when?.outcome === step.when?.outcome &&
      Array.isArray(step.dependsOn) && step.dependsOn.length === (saved.dependsOn?.length ?? 0) &&
      step.dependsOn.every((id, i) => id === saved.dependsOn?.[i] && plan.steps.slice(0, index).some(parent => parent.nodeId === id));
  });
}

export function ReviewRunButton(props: Props) {
  const { t } = useTranslation("automation");
  const [open, setOpen] = useState(false);
  const close = () => { setOpen(false); props.refresh(); };
  const confirm = (plan: ReviewedPreview) => {
    const current = props.pendingRuns.begin(plan);
    setOpen(false);
    void props.confirm(current).then(result => {
      if (result.status !== "running" && result.status !== "cancelling") props.pendingRuns.finish(current);
    }, () => undefined);
  };
  return <Dialog open={open} onOpenChange={value => value ? setOpen(true) : close()}>
    <DialogTrigger asChild><Button disabled={props.disabled}><Play />{t("run")}</Button></DialogTrigger>
    {open && <ReviewPlan {...props} close={close} confirm={confirm} />}
  </Dialog>;
}

function ReviewPlan({ workflow, collections, queryRoot, disabled, confirm, close }: Omit<Props, "confirm"> & {
  close: () => void; confirm: (plan: ReviewedPreview) => void;
}) {
  const { t } = useTranslation("automation");
  const preview = useQuery({
    queryKey: [...queryRoot, "preview", workflow.id, workflow.revision],
    queryFn: ({ signal }) => previewWorkflow(workflow.id, signal),
    retry: false, gcTime: 0, refetchOnMount: "always", refetchOnWindowFocus: false,
  });
  const plan = preview.isSuccess && preview.isFetchedAfterMount && !preview.isFetching && matches(workflow, preview.data)
    ? preview.data : null;
  const parent = (id: string) => t("stepNumber", { number: workflow.steps.findIndex(step => step.nodeId === id) + 1 });
  return <DialogContent className="max-h-[90dvh] overflow-y-auto [overflow-wrap:anywhere]">
    <DialogHeader>
      <DialogTitle>{t("reviewRun")}</DialogTitle>
      <DialogDescription>{t("previewHint")}</DialogDescription>
    </DialogHeader>
    <DialogBody>
      <p><strong><bdi>{workflow.name}</bdi></strong> · {t("version", { number: workflow.revision })}</p>
      <small dir="ltr">{workflow.id}</small>
      {preview.isFetching ? <p role="status">{t("loading")}</p> : !plan ? <p role="alert">{t("previewUnavailable")}</p> :
        <ol className="mt-4 space-y-4">{plan.steps.map(step => <li key={step.ordinal}>
          <strong>{t("stepNumber", { number: step.ordinal + 1 })} · <bdi>{workflow.steps[step.ordinal].name}</bdi></strong>
          <p>{t(step.task)} · {t(step.retrievalMode ?? "defaultMode")} · {t(step.language === "ar" ? "arabic" : "english")}</p>
          <p>{t("collection")} <bdi>{collections.find(c => c.id === step.collectionId)?.name}</bdi> <bdi dir="ltr">{step.collectionId}</bdi></p>
          {step.documentId && <p>{t("document")} <bdi dir="ltr">{step.documentId}</bdi> · {t("observedVersion", { number: step.observedDocumentVersion ?? 0 })}</p>}
          {step.usePreviousDocument && <p>{t("previousDocument")}</p>}
          {step.dependsOn.length > 0 && <p>{t("parentSummary", { steps: step.dependsOn.map(parent).join(" · ") })}</p>}
          {step.sourceNodeId && <p>{t("sourceParent")} · {parent(step.sourceNodeId)}</p>}
          {step.when && <p>{t("conditionOutcome")} · {parent(step.when.nodeId)} · {t(step.when.outcome === "completed" ? "status.completed" : "status.refused")}</p>}
        </li>)}</ol>}
    </DialogBody>
    <DialogFooter>
      <Button variant="ghost" onClick={close}>{t("cancel")}</Button>
      <Button disabled={disabled || !plan} onClick={() => {
        if (plan && !disabled) confirm({
          workflowId: plan.workflowId, workflowRevision: plan.workflowRevision, previewFingerprint: plan.previewFingerprint,
        });
      }}>{t("confirmRun")}</Button>
    </DialogFooter>
  </DialogContent>;
}
