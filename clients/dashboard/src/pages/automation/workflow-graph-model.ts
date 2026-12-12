import type { WorkflowStep } from "@/api/automation";

export function enableWorkflowGraph(steps: WorkflowStep[]): WorkflowStep[] {
  const ids = steps.map(() => crypto.randomUUID());
  return steps.map((step, index) => ({
    ...step,
    nodeId: ids[index],
    dependsOn: index ? [ids[index - 1]] : [],
    sourceNodeId: step.usePreviousDocument ? ids[index - 1] : null,
    usePreviousDocument: false,
  }));
}

export function removeWorkflowStep(steps: WorkflowStep[], index: number): WorkflowStep[] {
  const removed = steps[index]?.nodeId;
  if (removed && steps.some(step => step.dependsOn?.includes(removed))) return steps;
  return steps.filter((_, position) => position !== index).map((step, position) =>
    !removed && position === 0 ? { ...step, usePreviousDocument: false } : step);
}

export function dependsOnNode(steps: WorkflowStep[], step: WorkflowStep, target: string, seen = new Set<string>()): boolean {
  return step.dependsOn?.some(id => {
    if (id === target) return true;
    if (seen.has(id)) return false;
    seen.add(id);
    const parent = steps.find(candidate => candidate.nodeId === id);
    return !!parent && dependsOnNode(steps, parent, target, seen);
  }) ?? false;
}
