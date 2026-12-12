using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Automation;
using GhaylAI.Modules.Automation.Contracts;
using GhaylAI.Modules.Automation.Services;
using GhaylAI.Modules.Identity.Contracts.DTOs;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Automation.Tests;

public sealed class ConnectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghayl-automation-" + Guid.NewGuid().ToString("N"));
    public ConnectorTests() => Directory.CreateDirectory(_root);
    private AutomationOptions Configuration() => new()
    {
        AllowedRoots = [_root], LocalSources = [new() { Id = "approved", Label = "Policies", Path = _root, TenantIds = ["tenant-a"] }],
    };
    private LocalSourcePolicy Policy(AutomationOptions? config = null) => new(Options.Create(config ?? Configuration()), Options.Create(new KnowledgeOptions()));

    [Fact]
    public async Task Scanner_ignores_hidden_configuration_and_unrecognized_files()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "policy.md"), "# Policy\nA supported document.");
        await File.WriteAllTextAsync(Path.Combine(_root, ".hidden.txt"), "secret");
        await File.WriteAllTextAsync(Path.Combine(_root, "credentials.txt"), "secret");
        await File.WriteAllTextAsync(Path.Combine(_root, "appsettings.production.md"), "secret");
        await File.WriteAllTextAsync(Path.Combine(_root, "script.js"), "alert('not a document');");
        Policy().Scan("tenant-a", "approved", CancellationToken.None).Select(f => f.RelativePath).ShouldBe(["policy.md"]);
    }

    [Fact]
    public void Tenant_binding_and_sibling_paths_are_rejected()
    {
        Should.Throw<CustomException>(() => Policy().Resolve("tenant-b", "approved"));
        var config = Configuration();
        config.LocalSources[0].Path = _root + "-sibling";
        Directory.CreateDirectory(config.LocalSources[0].Path);
        try { Should.Throw<CustomException>(() => Policy(config).Resolve("tenant-a", "approved")); }
        finally { Directory.Delete(config.LocalSources[0].Path); }
        Should.Throw<CustomException>(() => Policy().Resolve("tenant-a", "../../etc"));
    }

    [Fact]
    public async Task Symbolic_links_are_rejected_before_opening_source_content()
    {
        string target = Path.Combine(_root, "original.txt");
        await File.WriteAllTextAsync(target, "Approved text.");
        File.CreateSymbolicLink(Path.Combine(_root, "linked.txt"), target);
        Should.Throw<CustomException>(() => Policy().Scan("tenant-a", "approved", CancellationToken.None)).Message.ShouldBe("automation_source_link_rejected");
    }

    [Fact]
    public async Task File_count_and_total_size_are_checked_before_import()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "one.txt"), "first");
        await File.WriteAllTextAsync(Path.Combine(_root, "two.txt"), "second");
        var config = Configuration();
        config.MaxFilesPerSync = 1;
        Should.Throw<CustomException>(() => Policy(config).Scan("tenant-a", "approved", CancellationToken.None));
        config.MaxFilesPerSync = 100;
        config.MaxTotalBytesPerSync = 5;
        Should.Throw<CustomException>(() => Policy(config).Scan("tenant-a", "approved", CancellationToken.None));
    }

    [Fact]
    public async Task Duplicate_case_paths_are_rejected_consistently_across_filesystems()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "policy.md"), "first");
        await File.WriteAllTextAsync(Path.Combine(_root, "POLICY.md"), "second");
        if (Directory.GetFiles(_root).Length == 1) return;
        Should.Throw<CustomException>(() => Policy().Scan("tenant-a", "approved", CancellationToken.None)).Message.ShouldBe("automation_source_duplicate_path");
    }

    [Fact]
    public async Task Changed_file_during_scan_is_not_imported_from_a_stale_snapshot()
    {
        string file = Path.Combine(_root, "policy.txt");
        await File.WriteAllTextAsync(file, "first");
        var policy = Policy();
        var candidate = policy.Scan("tenant-a", "approved", CancellationToken.None).Single();
        await File.WriteAllTextAsync(file, "a changed document");
        await Should.ThrowAsync<CustomException>(() => policy.ReadAsync("tenant-a", "approved", candidate, CancellationToken.None));
    }

    [Fact]
    public async Task Failed_import_rolls_back_document_and_mapping_then_can_be_retried()
    {
        using var store = new AutomationTestDatabase();
        using var gates = new AutomationConcurrency();
        await using var db = store.Create("tenant-a");
        await using var knowledgeDb = store.Knowledge("tenant-a");
        Guid owner = Guid.NewGuid();
        var access = AutomationTestDatabase.Access(db, owner);
        var knowledgeAccess = new KnowledgeAccess(knowledgeDb, AutomationTestDatabase.Caller("tenant-a", owner));
        var profiles = Substitute.For<IUserProfileService>();
        profiles.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call => new UserDto { Id = call.ArgAt<string>(0), IsActive = true });
        var collectionService = new KnowledgeCollections(knowledgeDb, knowledgeAccess, profiles, TimeProvider.System);
        var collection = await collectionService.CreateAsync(new CollectionRequest("Rollback policies"), CancellationToken.None);
        var knowledgeOptions = Options.Create(new KnowledgeOptions());
        var documents = new KnowledgeDocuments(knowledgeDb, knowledgeAccess, new DocumentExtractor(knowledgeOptions), TimeProvider.System);
        var retriever = Substitute.For<IKnowledgeRetriever>();
        var assistant = new KnowledgeAssistant(knowledgeDb, knowledgeAccess, retriever, Substitute.For<IChatClient>(), knowledgeOptions, TimeProvider.System);
        var adapter = new AutomationKnowledge(access, collectionService, documents, retriever, assistant, knowledgeDb);
        var config = Configuration();
        var failing = Substitute.For<IAutomationKnowledge>();
        failing.EnsureCollectionAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => adapter.EnsureCollectionAsync(call.ArgAt<Guid>(0), call.ArgAt<bool>(1), call.ArgAt<CancellationToken>(2)));
        failing.ImportAsync(Arg.Any<Guid>(), Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(ImportThenFail);
        async Task<DocumentDto> ImportThenFail(NSubstitute.Core.CallInfo call)
        {
            await adapter.ImportAsync(call.ArgAt<Guid>(0), call.ArgAt<Stream>(1), call.ArgAt<string>(2), call.ArgAt<Guid?>(3), call.ArgAt<CancellationToken>(4));
            throw new IOException("Simulated failure after document persistence.");
        }
        var failingService = new LocalConnectors(db, knowledgeDb, access, failing, Policy(config), gates, Options.Create(config), TimeProvider.System);
        await File.WriteAllTextAsync(Path.Combine(_root, "policy.txt"), "The approved retention period is seven years.");
        var connector = await failingService.SaveAsync(null, new("Policies", "approved", collection.Id), CancellationToken.None);

        var failed = await failingService.SyncAsync(connector.Id, CancellationToken.None);

        failed.Status.ShouldBe("failed");
        failed.FailedRelativePath.ShouldBe("policy.txt");
        failed.Imported.ShouldBe(0);
        (await documents.ListAsync(collection.Id, CancellationToken.None)).ShouldBeEmpty();
        (await db.ConnectorFiles.CountAsync()).ShouldBe(0);
        var retryService = new LocalConnectors(db, knowledgeDb, access, adapter, Policy(config), gates, Options.Create(config), TimeProvider.System);
        var retry = await retryService.SyncAsync(connector.Id, CancellationToken.None);
        retry.Status.ShouldBe("completed");
        retry.Imported.ShouldBe(1);
        (await documents.ListAsync(collection.Id, CancellationToken.None)).Count.ShouldBe(1);
        (await db.ConnectorFiles.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Real_sync_is_idempotent_versions_changes_preserves_missing_documents_and_enforces_ownership()
    {
        using var store = new AutomationTestDatabase();
        using var gates = new AutomationConcurrency();
        await using var db = store.Create("tenant-a");
        await using var knowledgeDb = store.Knowledge("tenant-a");
        Guid owner = Guid.NewGuid();
        var access = AutomationTestDatabase.Access(db, owner);
        var caller = AutomationTestDatabase.Caller("tenant-a", owner);
        var knowledgeAccess = new KnowledgeAccess(knowledgeDb, caller);
        var profiles = Substitute.For<IUserProfileService>();
        profiles.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call => new UserDto { Id = call.ArgAt<string>(0), IsActive = true });
        var collectionService = new KnowledgeCollections(knowledgeDb, knowledgeAccess, profiles, TimeProvider.System);
        var collection = await collectionService.CreateAsync(new CollectionRequest("Approved policies"), CancellationToken.None);
        var knowledgeOptions = Options.Create(new KnowledgeOptions());
        var documents = new KnowledgeDocuments(knowledgeDb, knowledgeAccess, new DocumentExtractor(knowledgeOptions), TimeProvider.System);
        var retriever = Substitute.For<IKnowledgeRetriever>();
        var assistant = new KnowledgeAssistant(knowledgeDb, knowledgeAccess, retriever, Substitute.For<IChatClient>(), knowledgeOptions, TimeProvider.System);
        var adapter = new AutomationKnowledge(access, collectionService, documents, retriever, assistant, knowledgeDb);
        var config = Configuration();
        var service = new LocalConnectors(db, knowledgeDb, access, adapter, Policy(config), gates, Options.Create(config), TimeProvider.System);
        string path = Path.Combine(_root, "policy.txt");
        await File.WriteAllTextAsync(path, "The approved retention period is seven years.");
        var connector = await service.SaveAsync(null, new("Policies", "approved", collection.Id), CancellationToken.None);
        var first = await service.SyncAsync(connector.Id, CancellationToken.None);
        first.Status.ShouldBe("completed"); first.Imported.ShouldBe(1);
        var imported = (await documents.ListAsync(collection.Id, CancellationToken.None)).Single();
        imported.Version.ShouldBe(1);
        var unchanged = await service.SyncAsync(connector.Id, CancellationToken.None);
        unchanged.Unchanged.ShouldBe(1); unchanged.Updated.ShouldBe(0);

        string temporaryPath = Path.Combine(_root, "rename.tmp");
        string renamedPath = Path.Combine(_root, "Policy.txt");
        File.Move(path, temporaryPath);
        File.Move(temporaryPath, renamedPath);
        var renamed = await service.SyncAsync(connector.Id, CancellationToken.None);
        renamed.Status.ShouldBe("completed");
        renamed.Unchanged.ShouldBe(1);
        renamed.Imported.ShouldBe(0);
        renamed.Missing.ShouldBe(0);
        (await documents.ListAsync(collection.Id, CancellationToken.None)).Single().Id.ShouldBe(imported.Id);

        await File.WriteAllTextAsync(renamedPath, "The approved retention period is eight years.");
        var changed = await service.SyncAsync(connector.Id, CancellationToken.None);
        changed.Status.ShouldBe("completed"); changed.Updated.ShouldBe(1);
        var current = (await documents.ListAsync(collection.Id, CancellationToken.None)).Single();
        current.Id.ShouldBe(imported.Id); current.Version.ShouldBe(2);
        File.Delete(renamedPath);
        var missing = await service.SyncAsync(connector.Id, CancellationToken.None);
        missing.Missing.ShouldBe(1);
        (await documents.ListAsync(collection.Id, CancellationToken.None)).Count.ShouldBe(1);
        (await db.ConnectorFiles.CountAsync()).ShouldBe(1);

        await documents.DeleteAsync(current.Id, CancellationToken.None);
        await File.WriteAllTextAsync(path, "The approved retention period is nine years.");
        var reimported = await service.SyncAsync(connector.Id, CancellationToken.None);
        reimported.Status.ShouldBe("completed");
        reimported.Imported.ShouldBe(1);
        reimported.Missing.ShouldBe(0);
        var replacement = (await documents.ListAsync(collection.Id, CancellationToken.None)).Single();
        replacement.Id.ShouldNotBe(current.Id);
        var replacementMapping = await db.ConnectorFiles.SingleAsync();
        replacementMapping.DocumentId.ShouldBe(replacement.Id);
        replacementMapping.RelativePath.ShouldBe("policy.txt");

        var stranger = new LocalConnectors(db, knowledgeDb, AutomationTestDatabase.Access(db, Guid.NewGuid()), adapter, Policy(config), gates, Options.Create(config), TimeProvider.System);
        await Should.ThrowAsync<NotFoundException>(() => stranger.SyncAsync(connector.Id, CancellationToken.None));
        await service.DeleteAsync(connector.Id, CancellationToken.None);
        (await documents.ListAsync(collection.Id, CancellationToken.None)).Count.ShouldBe(1);
    }

    public void Dispose() => Directory.Delete(_root, true);
}
