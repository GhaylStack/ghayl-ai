import { useId } from "react";
import { useTranslation } from "react-i18next";
import type { WorkflowStep } from "@/api/automation";

import { dependsOnNode } from "./workflow-graph-model";

export function WorkflowDependencies({ step, steps, change }: {
  step: WorkflowStep; steps: WorkflowStep[]; change: (next: WorkflowStep) => void
}) {
  const { t } = useTranslation("automation");
  const field = useId();
  const node = step.nodeId;
  if (!node) return null;
  const available = steps.filter(candidate =>
    candidate.nodeId && candidate.nodeId !== node && !dependsOnNode(steps, candidate, node));
  const parents = available.filter(candidate => step.dependsOn?.includes(candidate.nodeId!));
  const toggle = (id: string, checked: boolean) => change({
    ...step,
    dependsOn: checked ? [...(step.dependsOn ?? []), id] : step.dependsOn?.filter(parent => parent !== id),
    when: !checked && step.when?.nodeId === id ? null : step.when,
    sourceNodeId: !checked && step.sourceNodeId === id ? null : step.sourceNodeId,
  });
  const sourceOptions = parents.filter(parent => parent.collectionId === step.collectionId);

  return <fieldset className="automation-field automation-dependencies">
    <legend>{t("dependencies")}</legend>
    {available.map(candidate => <label className="automation-check" key={candidate.nodeId}>
      <input type="checkbox" checked={step.dependsOn?.includes(candidate.nodeId!) ?? false}
        onChange={event => toggle(candidate.nodeId!, event.target.checked)} />{candidate.name}
    </label>)}
    {parents.length === 0 && <p className="automation-muted">{t("noDependencies")}</p>}
    {parents.length > 0 && <>
      <label htmlFor={field}>{t("conditionParent")}</label>
      <select id={field} value={step.when?.nodeId ?? ""}
        onChange={event => change({ ...step, when: event.target.value ? { nodeId: event.target.value, outcome: "completed" } : null })}>
        <option value="">{t("alwaysAfterParents")}</option>
        {parents.map(parent => <option key={parent.nodeId} value={parent.nodeId!}>{parent.name}</option>)}
      </select>
      {step.when && <>
        <label htmlFor={field + "-outcome"}>{t("conditionOutcome")}</label>
        <select id={field + "-outcome"} value={step.when.outcome} onChange={event => {
          if (!step.when) return;
          const outcome = event.target.value === "refused" ? "refused" : "completed";
          change({ ...step, when: { ...step.when, outcome },
            sourceNodeId: outcome === "refused" && step.sourceNodeId === step.when.nodeId ? null : step.sourceNodeId });
        }}>
          <option value="completed">{t("status.completed")}</option>
          <option value="refused">{t("status.refused")}</option>
        </select>
      </>}
      {step.task !== "retrieve" && sourceOptions.length > 0 && <>
        <label htmlFor={field + "-source"}>{t("sourceParent")}</label>
        <select id={field + "-source"} value={step.sourceNodeId ?? ""} onChange={event => {
          const sourceNodeId = event.target.value || null;
          change({ ...step, sourceNodeId, documentId: sourceNodeId ? null : step.documentId });
        }}>
          <option value="">{t("chooseDocument")}</option>
          {sourceOptions.filter(parent => step.when?.outcome !== "refused" || step.when.nodeId !== parent.nodeId).map(parent =>
            <option key={parent.nodeId} value={parent.nodeId!}>{parent.name}</option>)}
        </select>
      </>}
    </>}
  </fieldset>;
}

export function WorkflowParentLabels({ step, steps }: { step: WorkflowStep; steps: WorkflowStep[] }) {
  const { t } = useTranslation("automation");
  const names = steps.filter(candidate => candidate.nodeId && step.dependsOn?.includes(candidate.nodeId))
    .map(candidate => candidate.name);
  return names.length > 0 ? <small>{t("parentSummary", { steps: names.join(" · ") })}</small> : null;
}
