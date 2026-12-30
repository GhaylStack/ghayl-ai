using System.Globalization;
using System.Resources;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Web.Localization;
using GhaylAI.Modules.Automation.Contracts;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Automation.Localization;
using GhaylAI.Modules.Automation.Services;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using static Automation.Tests.AutomationFailureFixture;

namespace Automation.Tests;

[Trait("Acceptance", "L1")]
public sealed class AutomationFailureBoundaryTests : IDisposable
{
    private readonly AutomationFailureFixture _fixture = new();
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private KnowledgeWorkflows Workflows => _fixture.Get<KnowledgeWorkflows>();
    private LocalConnectors Connectors => _fixture.Get<LocalConnectors>();
    private AutomationDbContext Database => _fixture.Get<AutomationDbContext>();
    private string FilePath(string name) => Path.Combine(_fixture.Root.FullName, name);
    private async Task<Guid> CollectionAsync() =>
        (await _fixture.Get<KnowledgeCollections>().CreateAsync(new("Private collection"), Token)).Id;
    private static WorkflowStep Retrieve(Guid collection) =>
        new("Lookup", "retrieve", "synthetic-lookup", collection, Language: "en", RetrievalMode: "lexical");

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Text_limits_and_step_validation_preserve_the_original_failure()
    {
        var step = Retrieve(await CollectionAsync());
        Task CheckSave(WorkflowStep[] steps, string key, string name = "Draft") =>
            ExpectAsync(() => Workflows.SaveAsync(null, new(name, steps), Token), 400, key);

        await CheckSave([step], "automation_invalid_text", " ");
        await CheckSave([step with { Name = new string('n', 81) }], "automation_invalid_text");
        await CheckSave([step with { Prompt = new string('p', 2001) }], "automation_invalid_text");
        await ExpectAsync(() => Connectors.SaveAsync(null, new(" ", "files", step.CollectionId), Token), 400, "automation_invalid_text");
        await CheckSave([], "automation_step_limit");
        await CheckSave(Enumerable.Repeat(step, 9).ToArray(), "automation_step_limit");
        await CheckSave([null!], "automation_invalid_step");
        await CheckSave([step with { Language = "unknown" }], "automation_invalid_step");
        var first = step with { NodeId = Owner };
        var second = step with { NodeId = step.CollectionId };
        await CheckSave([first, first], "automation_invalid_step");
        await CheckSave([first with { DependsOn = [Guid.Empty] }, second], "automation_invalid_step");
        await CheckSave([first with { DependsOn = [step.CollectionId] }, second with { DependsOn = [Owner] }], "automation_invalid_step");
        Assert.False(await Database.Workflows.AnyAsync(Token));
        Assert.False(await Database.Connectors.AnyAsync(Token));
    }

    [Fact]
    public async Task Revision_preview_and_run_key_failures_do_not_create_claims()
    {
        var draft = new WorkflowRequest("Draft", [Retrieve(await CollectionAsync())]);
        var saved = await Workflows.SaveAsync(null, draft, Token);
        var revision = saved.Revision;
        await ExpectAsync(() => Workflows.SaveAsync(saved.Id, draft with { Revision = 0 }, Token), 409, "automation_revision_changed");
        await ExpectAsync(() => Workflows.RunAsync(saved.Id, revision + 1, Token), 409, "automation_revision_changed");
        await ExpectAsync(() => Workflows.RunAsync(saved.Id, revision, "short", Token), 400, "automation_invalid_run_key");
        await ExpectAsync(() => Workflows.RunAsync(saved.Id, revision, new string('z', 64) + "." + Owner, Token), 400, "automation_invalid_run_key");
        var preview = await Workflows.PreviewAsync(saved.Id, Token);
        string changed = (preview.PreviewFingerprint[0] == '0' ? "1" : "0") + preview.PreviewFingerprint[1..];
        await ExpectAsync(() => Workflows.RunAsync(saved.Id, revision, changed + "." + Owner, Token), 409, "automation_preview_changed");
        Assert.False(await Database.Runs.AnyAsync(Token));
    }

    [Fact]
    public async Task Empty_retrieval_persists_refusal_and_skips_the_dependent_step()
    {
        var step = Retrieve(await CollectionAsync());
        var next = step with { Task = "summarize", UsePreviousDocument = true };
        var saved = await Workflows.SaveAsync(null, new("Draft", [step, next]), Token);
        await Assert.ThrowsAsync<ForbiddenException>(() => Workflows.PreviewAsync(saved.Id, Token));
        Assert.False(await Database.Runs.AnyAsync(Token));
        _fixture.GrantAsk();
        var preview = await Workflows.PreviewAsync(saved.Id, Token);
        string key = preview.PreviewFingerprint + "." + Owner;
        var run = await Workflows.RunAsync(saved.Id, saved.Revision, key, Token);
        Assert.Equal("refused", run.Status);
        run.Steps.Count.ShouldBe(2);
        Assert.Equal("refused", run.Steps[0].Status);
        Assert.Equal("no_evidence", run.Steps[0].ErrorCode);
        Assert.Equal("skipped", run.Steps[1].Status);
        Assert.Equal("previous_step_failed", run.Steps[1].ErrorCode);
        await ExpectAsync(() => Workflows.CancelRunAsync(run.Id, Token), 409, "automation_run_not_running");
        await ExpectAsync(() => Workflows.RunAsync(saved.Id, saved.Revision + 1, key, Token), 409, "automation_revision_changed");

        using var scope = _fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
        var stored = await db.Runs.AsNoTracking().SingleAsync(Token);
        Assert.Equal(run.Id, stored.Id);
        Assert.Equal("refused", stored.Status);
        Assert.DoesNotContain(step.Prompt, stored.ResultsJson, StringComparison.Ordinal);
        using var results = JsonDocument.Parse(stored.ResultsJson);
        Assert.Equal("no_evidence", results.RootElement[0].GetProperty("errorCode").GetString());
        Assert.Equal("previous_step_failed", results.RootElement[1].GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Running_records_protect_both_deletes()
    {
        var id = await CollectionAsync();
        var workflow = await Workflows.SaveAsync(null, new("Draft", [Retrieve(id)]), Token);
        var connector = await Connectors.SaveAsync(null, new("Folder", "files", id), Token);
        var now = _fixture.Get<TimeProvider>().GetUtcNow();
        Database.Runs.Add(new() { TenantId = Tenant, OwnerId = Owner, WorkflowId = workflow.Id,
            WorkflowName = workflow.Name, WorkflowRevision = workflow.Revision, StartedOnUtc = now });
        Database.Syncs.Add(new() { TenantId = Tenant, ConnectorId = connector.Id, StartedOnUtc = now });
        await Database.SaveChangesAsync(Token);
        await ExpectAsync(() => Workflows.DeleteAsync(workflow.Id, Token), 409, "automation_workflow_running");
        await ExpectAsync(() => Connectors.DeleteAsync(connector.Id, Token), 409, "automation_connector_running");
        Assert.True(await Database.Workflows.AnyAsync(Token));
        Assert.True(await Database.Connectors.AnyAsync(Token));
    }

    [Fact]
    public async Task Exhausted_admission_capacity_rejects_both_operations_before_persistence()
    {
        var id = await CollectionAsync();
        var workflow = await Workflows.SaveAsync(null, new("Draft", [Retrieve(id)]), Token);
        var connector = await Connectors.SaveAsync(null, new("Folder", "files", id), Token);
        var slots = _fixture.Get<AutomationConcurrency>();
        Assert.True(await slots.TryRunAsync(Token));
        Assert.True(await slots.TryRunAsync(Token));
        Assert.True(await slots.TrySyncAsync(Token));
        try
        {
            await ExpectAsync(() => Workflows.RunAsync(workflow.Id, Token), 409, "automation_busy");
            await ExpectAsync(() => Connectors.SyncAsync(connector.Id, Token), 409, "automation_busy");
            Assert.False(await Database.Runs.AnyAsync(Token));
            Assert.False(await Database.Syncs.AnyAsync(Token));
        }
        finally
        {
            slots.ReleaseRun();
            slots.ReleaseRun();
            slots.ReleaseSync();
        }
    }

    [Fact]
    public async Task Connector_definitions_preserve_source_and_revision_errors()
    {
        var request = new ConnectorRequest("Folder", "files", await CollectionAsync());
        foreach (string source in new[] { "denied", "relative", "missing" })
            await ExpectAsync(() => Connectors.SaveAsync(null, request with { SourceId = source }, Token), 400, "automation_source_unavailable");
        var saved = await Connectors.SaveAsync(null, request, Token);
        await ExpectAsync(() => Connectors.SaveAsync(null, request, Token), 409, "automation_connector_exists");
        await ExpectAsync(() => Connectors.SaveAsync(saved.Id, request with { Revision = 0 }, Token), 409, "automation_revision_changed");
        var changed = request with { Revision = saved.Revision, SourceId = "other" };
        await ExpectAsync(() => Connectors.SaveAsync(saved.Id, changed, Token), 400, "automation_connector_scope_immutable");
        Assert.Equal(saved, Assert.Single(await Connectors.ListAsync(Token)));
    }

    [Fact]
    public async Task A_second_scope_wins_both_optimistic_updates()
    {
        var id = await CollectionAsync();
        var workflow = new WorkflowRequest("Draft", [Retrieve(id)]);
        var connector = new ConnectorRequest("Folder", "files", id);
        var w = await Workflows.SaveAsync(null, workflow, Token);
        var c = await Connectors.SaveAsync(null, connector, Token);
        using var other = _fixture.NewScope();
        var writer = other.ServiceProvider;
        await writer.GetRequiredService<KnowledgeWorkflows>().SaveAsync(w.Id, workflow with { Revision = w.Revision }, Token);
        await writer.GetRequiredService<LocalConnectors>().SaveAsync(c.Id, connector with { Revision = c.Revision }, Token);
        await ExpectAsync(() => Workflows.SaveAsync(w.Id, workflow with { Revision = w.Revision }, Token), 409, "automation_revision_changed");
        Database.Entry(Database.Workflows.Local.Single()).State = EntityState.Detached;
        await ExpectAsync(() => Connectors.SaveAsync(c.Id, connector with { Revision = c.Revision }, Token), 409, "automation_revision_changed");
    }

    [Fact]
    public async Task A_scanned_file_is_bound_to_its_relative_path_and_size()
    {
        var source = _fixture.Get<LocalSourcePolicy>();
        string path = FilePath("sample.md");
        await File.WriteAllTextAsync(path, "first", Token);
        var snapshot = Assert.Single(source.Scan(Tenant, "files", Token));
        var mismatched = snapshot with { RelativePath = "other.md" };
        await ExpectAsync(() => source.ReadAsync(Tenant, "files", mismatched, Token), 400, "automation_source_path_rejected");
        await File.AppendAllTextAsync(path, " changed", Token);
        await ExpectAsync(() => source.ReadAsync(Tenant, "files", snapshot, Token), 409, "automation_source_changed");
    }

    [Theory]
    [InlineData("empty", "automation_source_file_size")]
    [InlineData("count", "automation_source_size_limit")]
    [InlineData("bytes", "automation_source_size_limit")]
    [InlineData("depth", "automation_source_depth_limit")]
    [InlineData("entries", "automation_source_entry_limit")]
    [InlineData("link", "automation_source_link_rejected")]
    public async Task Scan_failures_are_localizable_and_durable(string scenario, string key)
    {
        var saved = await Connectors.SaveAsync(null, new("Folder", "files", await CollectionAsync()), Token);
        switch (scenario)
        {
            case "empty":
                await File.WriteAllTextAsync(FilePath("empty.txt"), string.Empty, Token);
                break;
            case "count":
                await File.WriteAllTextAsync(FilePath("one.txt"), "a", Token);
                await File.WriteAllTextAsync(FilePath("two.txt"), "b", Token);
                break;
            case "bytes":
                await File.WriteAllTextAsync(FilePath("long.txt"), new string('a', 33), Token);
                break;
            case "depth":
                _fixture.Root.CreateSubdirectory("nested");
                break;
            case "entries":
                for (int i = 0; i <= 2000; i++)
                    await File.WriteAllBytesAsync(FilePath("." + i.ToString(CultureInfo.InvariantCulture)), Array.Empty<byte>(), Token);
                break;
            case "link":
                await File.WriteAllTextAsync(FilePath("target.dat"), "a", Token);
                File.CreateSymbolicLink(FilePath("alias.txt"), FilePath("target.dat"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }
        await CheckFailedSyncAsync(saved.Id, 400, key);
    }

    [Theory]
    [InlineData(false, 400)]
    [InlineData(true, 409)]
    public async Task Duplicate_path_status_depends_on_the_origin_of_the_collision(bool stored, int status)
    {
        var saved = await Connectors.SaveAsync(null, new("Folder", "files", await CollectionAsync()), Token);
        if (stored)
        {
            foreach (var path in new[] { "sample.md", "SAMPLE.md" })
                Database.ConnectorFiles.Add(new() { TenantId = Tenant, ConnectorId = saved.Id,
                    RelativePath = path, DocumentId = Guid.NewGuid(), DocumentVersion = 1 });
            await Database.SaveChangesAsync(Token);
        }
        else
        {
            // Deseret case partners use surrogate pairs. NTFS can store both names while
            // OrdinalIgnoreCase treats them as equal. Require two distinct directory entries.
            const string first = "sample-\U00010400.md";
            const string second = "sample-\U00010428.md";
            Assert.Equal(first, second, StringComparer.OrdinalIgnoreCase);
            await File.WriteAllTextAsync(FilePath(first), "a", Token);
            await File.WriteAllTextAsync(FilePath(second), "b", Token);
            _fixture.Root.GetFiles().Length.ShouldBe(2);
        }
        await CheckFailedSyncAsync(saved.Id, status, "automation_source_duplicate_path");
        using var scope = _fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
        Assert.Equal(stored ? 2 : 0, await db.ConnectorFiles.CountAsync(Token));
    }

    private async Task CheckFailedSyncAsync(Guid id, int status, string key)
    {
        // Sync turns a thrown error into a failed result. Observe the actual exception only
        // on this operation's execution context, then detach before rendering or asserting.
        var observing = new AsyncLocal<bool> { Value = true };
        CustomException? fault = null;
        void Observe(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (observing.Value && args.Exception is CustomException error) fault ??= error;
        }

        ConnectorSyncDto sync;
        AppDomain.CurrentDomain.FirstChanceException += Observe;
        try { sync = await Connectors.SyncAsync(id, Token); }
        finally
        {
            observing.Value = false;
            AppDomain.CurrentDomain.FirstChanceException -= Observe;
        }

        Assert.NotNull(fault);
        await CheckAsync(fault, status, key);
        Assert.Equal("failed", sync.Status);
        Assert.Equal(key, sync.ErrorCode);
        Assert.Null(sync.FailedRelativePath);
        Assert.Equal(0, sync.Imported);
        Assert.Equal(0, sync.Updated);
        using var scope = _fixture.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<AutomationDbContext>();
        var row = await db.Syncs.AsNoTracking().SingleAsync(Token);
        Assert.Equal(sync.Id, row.Id);
        Assert.Equal(id, row.ConnectorId);
        Assert.Equal("failed", row.Status);
        Assert.Equal(key, row.ErrorCode);
        Assert.Null(row.FailedRelativePath);
        Assert.NotNull(row.CompletedOnUtc);
        Assert.Equal("failed", (await db.Connectors.AsNoTracking().SingleAsync(Token)).LastStatus);
        var knowledge = scope.ServiceProvider.GetRequiredService<KnowledgeDbContext>();
        Assert.False(await knowledge.Documents.AnyAsync(Token));
    }

    // Frozen from the two baseline catalogs. Do not derive expected HTTP output from a live localizer.
    private static readonly Dictionary<string, (string English, string Arabic)> Messages =
        new(StringComparer.Ordinal)
        {
            ["automation_invalid_text"] = ("Complete the required text within the field limit.",
                "أكمل النص المطلوب ضمن حد الحقل."),
            ["automation_revision_changed"] = ("The item changed. Refresh before retrying.",
                "تغيّر العنصر. حدّث البيانات قبل إعادة المحاولة."),
            ["automation_invalid_run_key"] = ("The run request is invalid. Open a new execution preview.",
                "طلب التشغيل غير صالح. افتح معاينة تشغيل جديدة."),
            ["automation_preview_changed"] = ("The workflow preview changed. Review it before running again.",
                "تغيّرت معاينة المسار. راجعها قبل إعادة التشغيل."),
            ["automation_run_not_running"] = ("This run has already finished or needs review.",
                "انتهى هذا التشغيل أو يحتاج إلى مراجعة."),
            ["automation_workflow_running"] = ("This workflow is still running.",
                "لا يزال هذا المسار قيد التشغيل."),
            ["automation_busy"] = ("The execution capacity is busy. Try again after the current operation finishes.",
                "سعة التنفيذ مشغولة. أعد المحاولة بعد انتهاء العملية الحالية."),
            ["automation_previous_source_missing"] = ("The preceding step did not provide a document.",
                "لم توفر الخطوة السابقة مستندًا."),
            ["automation_step_limit"] = ("A workflow must contain one to eight steps within the configured limit.",
                "يجب أن يتضمن المسار خطوة إلى ثماني خطوات ضمن الحد المهيأ."),
            ["automation_invalid_step"] = ("Check the task, collection, document selection and language for each step.",
                "تحقق من المهمة والمجموعة واختيار المستند واللغة لكل خطوة."),
            ["automation_source_unavailable"] = ("This document source is not available for the current workspace.",
                "مصدر المستندات هذا غير متاح لمساحة العمل الحالية."),
            ["automation_source_entry_limit"] = ("The source folder has too many entries.",
                "يحتوي مجلد المصدر عناصر تتجاوز الحد."),
            ["automation_source_path_rejected"] = ("The source path is outside its approved boundary.",
                "مسار المصدر خارج نطاقه المعتمد."),
            ["automation_source_depth_limit"] = ("The source folder exceeds the permitted nesting depth.",
                "يتجاوز مجلد المصدر عمق المجلدات المسموح."),
            ["automation_source_duplicate_path"] = ("The source contains duplicate document paths.",
                "يحتوي المصدر مسارات مستندات مكررة."),
            ["automation_source_file_size"] = ("A source document is empty or exceeds the permitted file size.",
                "مستند المصدر فارغ أو يتجاوز الحجم المسموح."),
            ["automation_source_size_limit"] = ("The source exceeds the configured document-count or total-size limit.",
                "يتجاوز المصدر الحد المهيأ لعدد المستندات أو حجمها الإجمالي."),
            ["automation_source_changed"] = ("A source file changed during scanning. Retry the sync.",
                "تغيّر ملف مصدر أثناء الفحص. أعد المزامنة."),
            ["automation_source_link_rejected"] = ("Symbolic links are not permitted in document sources.",
                "لا تُسمح الروابط الرمزية في مصادر المستندات."),
            ["automation_connector_scope_immutable"] = ("An existing connector keeps its original source and collection.",
                "يحتفظ الموصل الموجود بمصدره ومجموعته الأصليين."),
            ["automation_connector_exists"] = ("This source is already connected to the selected collection.",
                "هذا المصدر متصل بالفعل بالمجموعة المحددة."),
            ["automation_connector_running"] = ("This connector is already synchronizing.",
                "تجري مزامنة هذا الموصل بالفعل."),
        };

    [Fact]
    public void Both_embedded_catalogs_contain_each_baseline_translation_without_fallback()
    {
        var resources = new ResourceManager(typeof(AutomationResources));
        var neutral = resources.GetResourceSet(CultureInfo.InvariantCulture, true, false);
        var arabic = resources.GetResourceSet(CultureInfo.GetCultureInfo("ar-OM"), true, false);
        Assert.NotNull(neutral);
        Assert.NotNull(arabic);
        Messages.Count.ShouldBe(22);
        foreach (var (key, expected) in Messages)
        {
            Assert.Equal(expected.English, neutral.GetString(key));
            Assert.Equal(expected.Arabic, arabic.GetString(key));
        }
    }

    private async Task ExpectAsync(Func<Task> operation, int status, string key) =>
        await CheckAsync(await Assert.ThrowsAsync<CustomException>(operation), status, key);

    private async Task CheckAsync(CustomException error, int status, string key)
    {
        Assert.IsType<CustomException>(error);
        Assert.Equal(status, (int)error.StatusCode);
        Assert.Equal(key, error.Message);
        Assert.Equal(key, error.MessageKey);
        Assert.Equal(typeof(AutomationResources), error.ResourceSource);
        Assert.Empty(error.MessageArgs);
        Assert.Empty(error.ErrorMessages);
        var app = new ApplicationBuilder(_fixture.Services);
        app.UseExceptionHandler();
        app.UseHeroLocalization();
        app.Run(_ => Task.FromException(error));
        var pipeline = app.Build();
        await CheckResponseAsync("en-US", status == 400 ? "Bad Request" : "Conflict", Messages[key].English);
        await CheckResponseAsync("ar-OM", status == 400 ? "طلب غير صالح" : "تعارض", Messages[key].Arabic);

        async Task CheckResponseAsync(string language, string title, string detail)
        {
            using var scope = _fixture.NewScope();
            using var body = new MemoryStream();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Request.Path = "/api/v1/automation";
            context.Request.Headers.AcceptLanguage = language;
            context.Response.Body = body;
            await pipeline(context);
            Assert.Equal(status, context.Response.StatusCode);
            Assert.Equal(language, context.Response.Headers.ContentLanguage.ToString());
            using var json = JsonDocument.Parse(body.ToArray());
            var problem = json.RootElement;
            Assert.Equal(status, problem.GetProperty("status").GetInt32());
            Assert.Equal(key, problem.GetProperty("code").GetString());
            Assert.Equal(title, problem.GetProperty("title").GetString());
            Assert.Equal(detail, problem.GetProperty("detail").GetString());
            Assert.False(problem.TryGetProperty("errors", out _));
        }
    }
}
