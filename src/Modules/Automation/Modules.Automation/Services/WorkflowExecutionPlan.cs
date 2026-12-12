using GhaylAI.Modules.Automation.Contracts;

namespace GhaylAI.Modules.Automation.Services;

internal sealed record WorkflowExecutionPlan(bool IsGraph, IReadOnlyList<int> Order)
{
    internal static WorkflowExecutionPlan Create(IReadOnlyList<WorkflowStep> steps)
    {
        var inputOrder = Enumerable.Range(0, steps.Count).ToArray();
        if (steps.All(step => step.NodeId is null && step.DependsOn is null && step.SourceNodeId is null && step.When is null))
            return new(false, inputOrder);

        if (steps.Any(step => !step.NodeId.HasValue || step.NodeId == Guid.Empty || step.UsePreviousDocument) ||
            steps.Select(step => step.NodeId).Distinct().Count() != steps.Count)
            throw AutomationErrors.Invalid("automation_invalid_step");

        var nodes = steps.ToDictionary(step => step.NodeId.GetValueOrDefault());

        foreach (var step in steps)
        {
            var parents = step.DependsOn ?? [];
            if (parents.Count >= steps.Count || parents.Distinct().Count() != parents.Count ||
                parents.Any(parent => !nodes.ContainsKey(parent) || parent == step.NodeId) ||
                (step.SourceNodeId is { } source && (!parents.Contains(source) || nodes[source].CollectionId != step.CollectionId)) ||
                (step.When is { } condition &&
                    (!parents.Contains(condition.NodeId) || condition.Outcome is not ("completed" or "refused") ||
                     (condition.Outcome == "refused" && condition.NodeId == step.SourceNodeId))))
                throw AutomationErrors.Invalid("automation_invalid_step");
        }

        // Keep input order as the tie-breaker between independent nodes.
        var order = new List<int>(steps.Count);
        var ready = new HashSet<Guid>();
        while (order.Count < steps.Count)
        {
            int next = inputOrder.FirstOrDefault(index =>
                !ready.Contains(steps[index].NodeId.GetValueOrDefault()) &&
                (steps[index].DependsOn?.All(ready.Contains) ?? true), -1);
            if (next < 0) throw AutomationErrors.Invalid("automation_invalid_step");
            ready.Add(steps[next].NodeId.GetValueOrDefault());
            order.Add(next);
        }
        return new(true, order);
    }
}
