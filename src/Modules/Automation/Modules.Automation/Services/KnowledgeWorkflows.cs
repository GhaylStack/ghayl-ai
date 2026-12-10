using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Automation.Contracts;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace GhaylAI.Modules.Automation.Services;

internal sealed record StoredStepResult(int Ordinal, string Name, string Task, string Status, string? ErrorCode,
    Guid? ConversationId, IReadOnlyList<SourceReference> Sources, Guid? MessageId = null, Guid? NodeId = null,
    DateTimeOffset? ReviewAfterUtc = null, bool RequiresReconciliation = false);

public sealed class KnowledgeWorkflows(AutomationDbContext db, AutomationAccess access, IAutomationKnowledge knowledge,
    AutomationConcurrency concurrency, IOptions<AutomationOptions> options, TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string Cancelling = "cancelling";

    public async Task<IReadOnlyList<WorkflowDto>> ListAsync(CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Read, ct).ConfigureAwait(false);
        return (await Owned().AsNoTracking().OrderByDescending(x => x.UpdatedOnUtc).Take(100).ToArrayAsync(ct).ConfigureAwait(false))
            .Select(ToDto).ToArray();
    }

    public async Task<WorkflowDto> SaveAsync(Guid? id, WorkflowRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await access.RequireAsync(AutomationPermissions.Manage, ct).ConfigureAwait(false);
        string name = AutomationErrors.Text(request.Name, 160);
        await ValidateStepsAsync(request.Steps, null, ct).ConfigureAwait(false);
        var workflow = id.HasValue ? await RequireAsync(id.Value, ct).ConfigureAwait(false)
            : new AutomationWorkflow { TenantId = access.RequireTenant(), OwnerId = access.Actor };
        if (id.HasValue)
        {
            if (request.Revision != workflow.Revision) throw AutomationErrors.Conflict("automation_revision_changed");
            workflow.Revision++;
        }
        else db.Workflows.Add(workflow);
        workflow.Name = name;
        workflow.StepsJson = JsonSerializer.Serialize(request.Steps, JsonOptions);
        workflow.UpdatedOnUtc = clock.GetUtcNow();
        await SaveChangesAsync(ct).ConfigureAwait(false);
        return ToDto(workflow);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Manage, ct).ConfigureAwait(false);
        var workflow = await RequireAsync(id, ct).ConfigureAwait(false);
        // Include every possible live deadline, even if settings changed since the run started.
        var cutoff = clock.GetUtcNow().AddSeconds(-MaximumTimeoutSeconds - ReviewGraceSeconds);
        var recent = db.Runs.AsNoTracking()
            .Where(r => r.WorkflowId == id && (r.Status == "running" || r.Status == Cancelling) && r.StartedOnUtc >= cutoff);
        await foreach (var run in recent.AsAsyncEnumerable().WithCancellation(ct).ConfigureAwait(false))
        {
            if (IsActive(RunStatus(run, StoredResults(run))))
                throw AutomationErrors.Conflict("automation_workflow_running");
        }
        db.Workflows.Remove(workflow);
        await SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WorkflowRunDto>> ListRunsAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Read, ct).ConfigureAwait(false);
        await RequireAsync(id, ct).ConfigureAwait(false);
        var runs = await db.Runs.AsNoTracking().Where(r => r.WorkflowId == id && r.OwnerId == access.Actor)
            .OrderByDescending(r => r.StartedOnUtc).Take(50).ToArrayAsync(ct).ConfigureAwait(false);
        return runs.Select(r => RunDto(r, [], StoredResults(r))).ToArray();
    }

    public async Task<WorkflowRunDto> ReadRunAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Read, ct).ConfigureAwait(false);
        var run = await RequireRunAsync(id, ct).ConfigureAwait(false);
        return await ProjectAsync(run, ct).ConfigureAwait(false);
    }

    public async Task CancelRunAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Execute, ct).ConfigureAwait(false);
        var run = await RequireRunAsync(id, ct).ConfigureAwait(false);
        if (run.Status is Cancelling or "cancelled") return;
        if (RunStatus(run, StoredResults(run)) != "running")
            throw AutomationErrors.Conflict("automation_run_not_running");

        int updated = await RunningRun(id).ExecuteUpdateAsync(
            setters => setters.SetProperty(candidate => candidate.Status, Cancelling), ct).ConfigureAwait(false);
        if (updated == 0)
        {
            run = await RequireRunAsync(id, ct).ConfigureAwait(false);
            if (run.Status is not (Cancelling or "cancelled"))
                throw AutomationErrors.Conflict("automation_run_not_running");
        }
    }

    public async Task<WorkflowPreviewDto> PreviewAsync(Guid id, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Read, ct).ConfigureAwait(false);
        await access.RequireAsync(AutomationPermissions.Execute, ct).ConfigureAwait(false);
        var workflow = await ReadDefinitionAsync(id, ct).ConfigureAwait(false);
        var steps = Steps(workflow);
        var versions = new int?[steps.Length];
        var plan = await ValidateStepsAsync(steps, versions, ct).ConfigureAwait(false);
        if (steps.Any(step => step.Task != "retrieve"))
            await access.RequireAsync(KnowledgePermissions.Ask, ct).ConfigureAwait(false);

        return CreatePreview(workflow, steps, plan, versions);
    }

    private static WorkflowPreviewDto CreatePreview(AutomationWorkflow workflow, WorkflowStep[] steps,
        WorkflowExecutionPlan plan, int?[] versions)
    {
        // Only allowlisted fields leave the preview. The saved revision binds the omitted names and prompts.
        var preview = new WorkflowPreviewDto(workflow.Id, workflow.Revision, plan.IsGraph, plan.Order.Select(ordinal =>
        {
            var step = steps[ordinal];
            return new WorkflowPreviewStepDto(ordinal, step.NodeId, step.Task, step.Language, step.RetrievalMode,
                step.CollectionId, step.DocumentId, versions[ordinal], step.UsePreviousDocument,
                step.DependsOn ?? [], step.SourceNodeId, step.When);
        }).ToArray());
        return preview with
        {
            PreviewFingerprint = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(preview, JsonOptions)))
        };
    }

    public Task<WorkflowRunDto> RunAsync(Guid id, CancellationToken ct) => RunAsync(id, null, ct);

    public Task<WorkflowRunDto> RunAsync(Guid id, int? expectedRevision, CancellationToken ct) =>
        RunAsync(id, expectedRevision, null, ct);

    public async Task<WorkflowRunDto> RunAsync(Guid id, int? expectedRevision, string? idempotencyKey, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Execute, ct).ConfigureAwait(false);
        Guid? claimId = null;
        string? previewFingerprint = null;
        if (idempotencyKey is not null)
        {
            (claimId, previewFingerprint) = ReadRunKey(id, expectedRevision, idempotencyKey);
            var previous = await FindClaimAsync(claimId.Value, id, ct).ConfigureAwait(false);
            if (previous is not null)
                return await ReplayAsync(previous, expectedRevision, ct).ConfigureAwait(false);
            await access.RequireAsync(AutomationPermissions.Read, ct).ConfigureAwait(false);
        }
        var workflow = await ReadDefinitionAsync(id, ct).ConfigureAwait(false);
        if (expectedRevision.HasValue && workflow.Revision != expectedRevision.Value)
            throw AutomationErrors.Conflict("automation_revision_changed");
        var steps = Steps(workflow);
        var reviewedVersions = claimId.HasValue ? new int?[steps.Length] : null;
        var plan = await ValidateStepsAsync(steps, reviewedVersions, ct).ConfigureAwait(false);
        if (reviewedVersions is not null &&
            !string.Equals(CreatePreview(workflow, steps, plan, reviewedVersions).PreviewFingerprint, previewFingerprint, StringComparison.Ordinal))
            throw AutomationErrors.Conflict("automation_preview_changed");

        if (!await concurrency.TryRunAsync(ct).ConfigureAwait(false))
        {
            var previous = claimId.HasValue ? await FindClaimAsync(claimId.Value, id, ct).ConfigureAwait(false) : null;
            if (previous is not null)
                return await ReplayAsync(previous, expectedRevision, ct).ConfigureAwait(false);
            throw AutomationErrors.Conflict("automation_busy");
        }
        try
        {
            // Validation may take time. Check again at admission, then run only the detached revision above.
            if (expectedRevision.HasValue && !await Owned().AnyAsync(w => w.Id == id && w.Revision == workflow.Revision, ct).ConfigureAwait(false))
                throw AutomationErrors.Conflict("automation_revision_changed");
            return await ExecuteAsync(workflow, steps, plan, claimId, reviewedVersions, ct).ConfigureAwait(false);
        }
        finally { concurrency.ReleaseRun(); }
    }

    private (Guid Id, string PreviewFingerprint) ReadRunKey(Guid workflowId, int? expectedRevision, string key)
    {
        const int fingerprintLength = 64;
        if (expectedRevision is null or < 1 || key.Length != fingerprintLength + 1 + 36 ||
            key[fingerprintLength] != '.' || !Guid.TryParseExact(key.AsSpan(fingerprintLength + 1), "D", out var nonce) ||
            nonce == Guid.Empty)
            throw AutomationErrors.Invalid("automation_invalid_run_key");

        string fingerprint = key[..fingerprintLength];
        if (!fingerprint.All(char.IsAsciiHexDigitLower))
            throw AutomationErrors.Invalid("automation_invalid_run_key");

        byte[] hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Scope = "automation-workflow-run-v1", Tenant = access.RequireTenant(), Actor = access.Actor,
                Workflow = workflowId, Preview = fingerprint, Nonce = nonce },
            JsonOptions));
        // Separate deterministic claims (UUIDv8) from existing run IDs (UUIDv7).
        hash[6] = (byte)((hash[6] & 0x0f) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return (new Guid(hash.AsSpan(0, 16), bigEndian: true), fingerprint);
    }

    private IQueryable<AutomationRun> OwnedRun(Guid id)
    {
        string tenant = access.RequireTenant();
        Guid actor = access.Actor;
        return db.Runs.Where(r => r.Id == id && r.TenantId == tenant && r.OwnerId == actor);
    }

    private IQueryable<AutomationRun> RunningRun(Guid id) =>
        OwnedRun(id).Where(r => r.Status == "running" && r.CompletedOnUtc == null);

    private async Task<AutomationRun> RequireRunAsync(Guid id, CancellationToken ct) =>
        await OwnedRun(id).AsNoTracking().SingleOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException();

    private Task<AutomationRun?> FindClaimAsync(Guid claimId, Guid workflowId, CancellationToken ct) =>
        OwnedRun(claimId).AsNoTracking().SingleOrDefaultAsync(r => r.WorkflowId == workflowId, ct);

    private async Task<WorkflowRunDto> ReplayAsync(AutomationRun run, int? expectedRevision, CancellationToken ct)
    {
        await access.RequireAsync(AutomationPermissions.Read, ct).ConfigureAwait(false);
        if (run.WorkflowRevision != expectedRevision)
            throw AutomationErrors.Conflict("automation_revision_changed");
        return await ProjectAsync(run, ct).ConfigureAwait(false);
    }

    private async Task<WorkflowRunDto> ExecuteAsync(AutomationWorkflow workflow, WorkflowStep[] steps, WorkflowExecutionPlan plan,
        Guid? claimId, int?[]? reviewedVersions, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        int timeoutSeconds = TimeoutSeconds;
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var run = new AutomationRun
        {
            TenantId = access.RequireTenant(), OwnerId = access.Actor, WorkflowId = workflow.Id, WorkflowName = workflow.Name,
            WorkflowRevision = workflow.Revision, StartedOnUtc = clock.GetUtcNow(),
        };
        var reviewAfter = run.StartedOnUtc.AddSeconds(timeoutSeconds + ReviewGraceSeconds);
        if (claimId.HasValue) run.Id = claimId.Value;
        db.Runs.Add(run);
        try
        {
            // Only the request that inserts the durable claim may execute a step.
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException error) when (claimId.HasValue && error.Entries.Count == 1 &&
            ReferenceEquals(error.Entries[0].Entity, run) && error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            SchemaName: AutomationDbContext.Schema,
            TableName: "Runs",
            ConstraintName: "PK_Runs"
        })
        {
            db.Entry(run).State = EntityState.Detached;
            var existing = await FindClaimAsync(claimId.Value, workflow.Id, ct).ConfigureAwait(false);
            if (existing is null) throw;
            return await ReplayAsync(existing, workflow.Revision, ct).ConfigureAwait(false);
        }
        db.Entry(run).State = EntityState.Detached;
        var results = new List<StoredStepResult>();
        IReadOnlyList<CitationDto> previous = [];
        var completedNodes = new Dictionary<Guid, (string Status, IReadOnlyList<CitationDto> Sources)>();
        foreach (int ordinal in plan.Order)
        {
            var step = steps[ordinal];
            string? skipReason = run.Status == "running" ? SkipReason(step, completedNodes) : "previous_step_failed";
            if (skipReason is not null)
            {
                results.Add(new(ordinal, step.Name, step.Task, "skipped", skipReason, null, [], NodeId: step.NodeId, ReviewAfterUtc: reviewAfter));
                if (step.NodeId is { } skippedNode) completedNodes.Add(skippedNode, ("skipped", []));
                continue;
            }
            // This committed checkpoint admits one step. Cancellation can stop later admissions,
            // while the already-admitted action may still finish.
            int resultIndex = results.Count;
            var marker = new StoredStepResult(ordinal, step.Name, step.Task, "running", null, null, [],
                NodeId: step.NodeId, ReviewAfterUtc: reviewAfter);
            results.Add(marker);
            bool askStarted = false;
            if (!await CheckpointAsync(run, results).ConfigureAwait(false))
            {
                results.RemoveAt(resultIndex);
                return await CompleteCancellationAsync(run.Id, steps, plan, results).ConfigureAwait(false);
            }
            try
            {
                await access.RequireAsync(AutomationPermissions.Execute, timeout.Token).ConfigureAwait(false);
                await knowledge.EnsureCollectionAsync(step.CollectionId, false, timeout.Token).ConfigureAwait(false);
                IReadOnlyList<CitationDto> sourceCandidates = step.UsePreviousDocument ? previous : [];
                if (step.SourceNodeId is { } sourceNode)
                    sourceCandidates = completedNodes[sourceNode].Sources;
                CitationDto? source = sourceCandidates.Count > 0 ? sourceCandidates[0] : null;
                Guid? document = source?.DocumentId ?? step.DocumentId;
                int? expectedDocumentVersion = reviewedVersions?[ordinal] ?? (plan.IsGraph ? source?.DocumentVersion : null);
                if ((step.SourceNodeId.HasValue || step.UsePreviousDocument) && source is null)
                    throw AutomationErrors.Invalid("automation_previous_source_missing");
                if (document.HasValue)
                {
                    var current = await knowledge.ReadDocumentAsync(document.Value, expectedDocumentVersion, timeout.Token).ConfigureAwait(false);
                    if (current.CollectionId != step.CollectionId || (expectedDocumentVersion.HasValue && current.Version != expectedDocumentVersion.Value))
                        throw new NotFoundException();
                }
                if (step.Task == "retrieve")
                {
                    previous = await knowledge.RetrieveAsync(new(step.Prompt, step.CollectionId, 5, step.RetrievalMode), timeout.Token).ConfigureAwait(false);
                    string status = previous.Count == 0 ? "refused" : "completed";
                    results[resultIndex] = marker with
                    {
                        Status = status, ErrorCode = previous.Count == 0 ? "no_evidence" : null,
                        Sources = previous.Select(c => new SourceReference(c.DocumentId, c.DocumentVersion, c.ChunkId)).ToArray()
                    };
                    if (!plan.IsGraph && status == "refused") run.Status = "refused";
                }
                else
                {
                    // The saved prompt is used verbatim. A prior output can select a document ID only;
                    // generated text is never interpreted as instructions or substituted into prompts.
                    askStarted = true;
                    var answer = await knowledge.AskAsync(new(step.Prompt, step.CollectionId, step.Task, document,
                        Language: step.Language, RetrievalMode: step.RetrievalMode,
                        ExpectedDocumentVersion: expectedDocumentVersion), timeout.Token).ConfigureAwait(false);
                    // Every step starts a fresh conversation. Bind the run to its original message so
                    // continuing that conversation later cannot replace this historical result.
                    var conversation = await knowledge.ReadConversationAsync(answer.ConversationId, timeout.Token).ConfigureAwait(false);
                    var message = conversation.Messages.Count > 0 ? conversation.Messages[0] : throw new NotFoundException();
                    previous = answer.Citations;
                    results[resultIndex] = marker with
                    {
                        Status = answer.Refused ? "refused" : "completed", ErrorCode = answer.Reason,
                        ConversationId = answer.ConversationId, MessageId = message.Id
                    };
                    if (!plan.IsGraph && answer.Refused) run.Status = "refused";
                }
            }
            catch (OperationCanceledException)
            {
                run.Status = "cancelled";
                results[resultIndex] = marker with
                { Status = "cancelled", ErrorCode = "automation_cancelled", RequiresReconciliation = askStarted };
            }
            catch (Exception error) when (error is CustomException or HttpRequestException or IOException or DbUpdateException)
            {
                run.Status = "failed";
                results[resultIndex] = marker with
                { Status = "failed", ErrorCode = ErrorCode(error), RequiresReconciliation = askStarted };
            }
            if (step.NodeId is { } node)
            {
                string stepStatus = results[resultIndex].Status;
                completedNodes.Add(node, (stepStatus, stepStatus == "completed" ? previous : []));
            }
            if (!await CheckpointAsync(run, results).ConfigureAwait(false))
                return await CompleteCancellationAsync(run.Id, steps, plan, results).ConfigureAwait(false);
        }
        if (run.Status == "running")
            run.Status = results.Exists(step => step.Status == "refused") ? "refused" : "completed";
        run.CompletedOnUtc = clock.GetUtcNow();
        if (!await CheckpointAsync(run, results).ConfigureAwait(false))
            return await CompleteCancellationAsync(run.Id, steps, plan, results).ConfigureAwait(false);
        using var finalTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await ProjectAsync(run, finalTimeout.Token).ConfigureAwait(false);
    }

    private async Task<bool> CheckpointAsync(AutomationRun run, List<StoredStepResult> results)
    {
        run.ResultsJson = JsonSerializer.Serialize(results, JsonOptions);
        string status = run.CompletedOnUtc.HasValue ? run.Status : "running";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int updated = await RunningRun(run.Id).ExecuteUpdateAsync(setters => setters
            .SetProperty(candidate => candidate.ResultsJson, run.ResultsJson)
            .SetProperty(candidate => candidate.Status, status)
            .SetProperty(candidate => candidate.CompletedOnUtc, run.CompletedOnUtc), timeout.Token).ConfigureAwait(false);
        return updated == 1;
    }

    private async Task<WorkflowRunDto> CompleteCancellationAsync(Guid id, WorkflowStep[] steps, WorkflowExecutionPlan plan,
        List<StoredStepResult> results)
    {
        foreach (int ordinal in plan.Order.Skip(results.Count))
        {
            var step = steps[ordinal];
            results.Add(new(ordinal, step.Name, step.Task, "skipped", "automation_cancelled", null, [], NodeId: step.NodeId));
        }
        string json = JsonSerializer.Serialize(results, JsonOptions);
        var completedAt = clock.GetUtcNow();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await OwnedRun(id).Where(run => run.Status == Cancelling && run.CompletedOnUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(run => run.ResultsJson, json)
                .SetProperty(run => run.Status, "cancelled")
                .SetProperty(run => run.CompletedOnUtc, completedAt), timeout.Token).ConfigureAwait(false);
        var current = await RequireRunAsync(id, timeout.Token).ConfigureAwait(false);
        return await ProjectAsync(current, timeout.Token).ConfigureAwait(false);
    }

    private async Task<WorkflowRunDto> ProjectAsync(AutomationRun run, CancellationToken ct)
    {
        var stored = StoredResults(run);
        string status = RunStatus(run, stored);
        var result = new List<WorkflowStepResultDto>();
        foreach (var item in stored.OrderBy(item => item.Ordinal))
        {
            string answer = string.Empty;
            IReadOnlyList<CitationDto> sources = [];
            bool revoked = false;
            try
            {
                if (item.ConversationId is { } conversationId)
                {
                    var conversation = await knowledge.ReadConversationAsync(conversationId, ct).ConfigureAwait(false);
                    var message = conversation.Messages.SingleOrDefault(candidate => candidate.Id == item.MessageId);
                    revoked = message is null || message.AccessRevoked;
                    if (!revoked && message is not null) { answer = message.Answer; sources = message.Citations; }
                }
                else if (item.Sources.Count > 0)
                {
                    var resolved = new List<CitationDto>();
                    foreach (var source in item.Sources)
                    {
                        var document = await knowledge.ReadDocumentAsync(source.DocumentId, source.DocumentVersion, ct).ConfigureAwait(false);
                        var section = document.Sections.SingleOrDefault(s => s.ChunkId == source.ChunkId) ?? throw new NotFoundException();
                        resolved.Add(new(resolved.Count + 1, document.Id, document.Version, document.Title, document.FileName,
                            section.ChunkId, section.PageNumber, section.Section, section.Text, 0,
                            string.Create(CultureInfo.InvariantCulture, $"/api/v1/knowledge/documents/{document.Id}?version={document.Version}")));
                    }
                    sources = resolved;
                }
            }
            catch (Exception error) when (error is ForbiddenException or NotFoundException) { revoked = true; }
            string stepStatus = item.Status == "running" && status == "interrupted" ? "interrupted" : item.Status;
            result.Add(new(item.Ordinal, item.Name, item.Task, stepStatus, item.ErrorCode, revoked ? string.Empty : answer,
                revoked ? [] : sources, revoked, item.ConversationId, item.NodeId,
                item.RequiresReconciliation || stepStatus == "interrupted"));
        }
        return RunDto(run, result, stored, status);
    }

    private async Task<WorkflowExecutionPlan> ValidateStepsAsync(IReadOnlyList<WorkflowStep>? steps,
        int?[]? observedVersions, CancellationToken ct)
    {
        if (steps is null || steps.Count < 1 || steps.Count > Math.Clamp(options.Value.MaxWorkflowSteps, 1, 8))
            throw AutomationErrors.Invalid("automation_step_limit");
        for (int index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            if (step is null) throw AutomationErrors.Invalid("automation_invalid_step");
            _ = AutomationErrors.Text(step.Name, 80);
            _ = AutomationErrors.Text(step.Prompt, 2000);
            if (step.Task is not ("retrieve" or "answer" or "summarize" or "extract") || step.Language is not ("ar" or "en") ||
                step.RetrievalMode is not (null or "lexical" or "semantic" or "hybrid") || step.CollectionId == Guid.Empty ||
                (step.UsePreviousDocument && (index == 0 || step.DocumentId.HasValue || step.Task == "retrieve")) ||
                (step.SourceNodeId.HasValue && (step.Task == "retrieve" || step.DocumentId.HasValue || step.UsePreviousDocument)) ||
                (step.Task is "summarize" or "extract" && !step.DocumentId.HasValue && !step.UsePreviousDocument && !step.SourceNodeId.HasValue) ||
                (step.Task == "retrieve" && step.DocumentId.HasValue))
                throw AutomationErrors.Invalid("automation_invalid_step");
            await knowledge.EnsureCollectionAsync(step.CollectionId, false, ct).ConfigureAwait(false);
            if (step.DocumentId is { } id)
            {
                var document = await knowledge.ReadDocumentAsync(id, null, ct).ConfigureAwait(false);
                if (document.Id != id || document.CollectionId != step.CollectionId) throw new NotFoundException();
                if (observedVersions is not null) observedVersions[index] = document.Version;
            }
        }
        return WorkflowExecutionPlan.Create(steps);
    }

    private static string? SkipReason(WorkflowStep step,
        Dictionary<Guid, (string Status, IReadOnlyList<CitationDto> Sources)> completedNodes)
    {
        if (step.When is { } condition && completedNodes[condition.NodeId].Status != condition.Outcome)
            return "condition_not_met";
        if (step.DependsOn?.Any(parent => parent != step.When?.NodeId && completedNodes[parent].Status != "completed") == true)
            return "dependency_unavailable";
        return null;
    }

    private IQueryable<AutomationWorkflow> Owned()
    {
        string tenant = access.RequireTenant();
        return db.Workflows.Where(x => x.TenantId == tenant && x.OwnerId == access.Actor);
    }
    private async Task<AutomationWorkflow> ReadDefinitionAsync(Guid id, CancellationToken ct) =>
        await Owned().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false) ?? throw new NotFoundException();
    private async Task<AutomationWorkflow> RequireAsync(Guid id, CancellationToken ct) =>
        await Owned().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false) ?? throw new NotFoundException();
    private static WorkflowStep[] Steps(AutomationWorkflow workflow) => JsonSerializer.Deserialize<WorkflowStep[]>(workflow.StepsJson, JsonOptions) ?? [];
    private static WorkflowDto ToDto(AutomationWorkflow workflow) => new(workflow.Id, workflow.Name, workflow.Revision, workflow.UpdatedOnUtc, Steps(workflow));
    private const int MaximumTimeoutSeconds = 600;
    private const int ReviewGraceSeconds = 30;
    private int TimeoutSeconds => Math.Clamp(options.Value.ExecutionTimeoutSeconds, 10, MaximumTimeoutSeconds);
    private static StoredStepResult[] StoredResults(AutomationRun run) =>
        JsonSerializer.Deserialize<StoredStepResult[]>(run.ResultsJson, JsonOptions) ?? [];

    private static bool IsActive(string status) => status is "running" or Cancelling;

    private string RunStatus(AutomationRun run, StoredStepResult[] stored)
    {
        // A stale checkpoint calls for human review. It cannot prove the worker stopped or authorize replay.
        var deadline = (stored.Length == 0 ? null : stored[0].ReviewAfterUtc) ?? run.StartedOnUtc.AddSeconds(TimeoutSeconds + ReviewGraceSeconds);
        return IsActive(run.Status) && deadline < clock.GetUtcNow() ? "interrupted" : run.Status;
    }

    private WorkflowRunDto RunDto(AutomationRun run, IReadOnlyList<WorkflowStepResultDto> steps,
        StoredStepResult[] stored, string? projectedStatus = null)
    {
        string status = projectedStatus ?? RunStatus(run, stored);
        return new(run.Id, run.WorkflowId, run.WorkflowName, run.WorkflowRevision, status, run.StartedOnUtc, run.CompletedOnUtc,
            steps, status == "interrupted" || Array.Exists(stored, item => item.RequiresReconciliation));
    }
    private async Task SaveChangesAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct).ConfigureAwait(false); }
        catch (DbUpdateConcurrencyException) { throw AutomationErrors.Conflict("automation_revision_changed"); }
    }
    internal static string ErrorCode(Exception error) => error switch
    {
        ForbiddenException => "access_denied",
        NotFoundException => "source_unavailable",
        CustomException custom when custom.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable => "service_unavailable",
        CustomException => "invalid_step",
        _ => "execution_failed",
    };
}
