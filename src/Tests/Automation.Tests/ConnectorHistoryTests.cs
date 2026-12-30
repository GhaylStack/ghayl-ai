using GhaylAI.Modules.Automation;
using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Automation.Services;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Automation.Tests;

public sealed class ConnectorHistoryTests
{
    [Theory]
    [InlineData("first", false)]
    [InlineData("first", true)]
    [InlineData("insert", false)]
    [InlineData("insert", true)]
    [InlineData("replace", false)]
    [InlineData("replace", true)]
    [InlineData("unchanged", false)]
    [InlineData("unchanged", true)]
    public async Task A_rolled_back_save_preserves_the_exact_sync_result(string prefix, bool cancel)
    {
        var token = TestContext.Current.CancellationToken;
        using var fixture = new AutomationFailureFixture();
        fixture.Get<IOptions<AutomationOptions>>().Value.MaxFilesPerSync = 3;
        var folder = fixture.Root.FullName;
        var collection = await fixture.Get<KnowledgeCollections>().CreateAsync(new("History"), token);
        var sync = fixture.Get<LocalConnectors>();
        var connector = await sync.SaveAsync(null, new("History", "files", collection.Id), token);
        var db = fixture.Get<AutomationDbContext>();
        var missing = Path.Combine(folder, "old.txt");
        var before = Path.Combine(folder, "a.txt");
        await File.WriteAllTextAsync(missing, "old", token);
        if (prefix is "replace" or "unchanged")
        {
            await File.WriteAllTextAsync(before, "initial", token);
        }

        Assert.Equal("completed", (await sync.SyncAsync(connector.Id, token)).Status);
        File.Move(missing, Path.Combine(folder, "old.tmp"));
        if (prefix is "insert" or "replace")
        {
            await File.WriteAllTextAsync(before, "new", token);
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "b.txt"), "last", token);
        using var interruption = CancellationTokenSource.CreateLinkedTokenSource(token);
        int faults = 0;
        void InterruptAfterMappingSave(object? sender, SavedChangesEventArgs args)
        {
            if (db.Database.CurrentTransaction is null ||
                !db.ConnectorFiles.Local.Any(row => row.RelativePath == "b.txt"))
            {
                return;
            }

            faults++;
            if (cancel)
            {
                interruption.Cancel();
                interruption.Token.ThrowIfCancellationRequested();
            }

            throw new IOException("Stop before the transaction commits.");
        }

        db.SavedChanges += InterruptAfterMappingSave;
        var result = await sync.SyncAsync(connector.Id, interruption.Token);
        db.SavedChanges -= InterruptAfterMappingSave;
        Assert.Equal(1, faults);
        Assert.Equal(cancel ? "cancelled" : "failed", result.Status);
        Assert.Equal("b.txt", result.FailedRelativePath);
        Assert.Equal(prefix == "insert" ? 1 : 0, result.Imported);
        Assert.Equal(prefix == "replace" ? 1 : 0, result.Updated);
        Assert.Equal(prefix == "unchanged" ? 1 : 0, result.Unchanged);
        Assert.Equal(1, result.Missing);
        Assert.Null(db.Database.CurrentTransaction);

        using var next = fixture.NewScope();
        var reader = next.ServiceProvider.GetRequiredService<LocalConnectors>();
        var restored = await reader.HistoryAsync(connector.Id, token);
        var persisted = Assert.Single(restored, row => row.Id == result.Id);
        Assert.Equal(result, persisted);

        var data = next.ServiceProvider.GetRequiredService<AutomationDbContext>();
        var content = next.ServiceProvider.GetRequiredService<KnowledgeDbContext>();
        Assert.False(await data.ConnectorFiles.AnyAsync(row => row.RelativePath == "b.txt", token));
        Assert.False(await content.Documents.AnyAsync(row => row.FileName == "b.txt", token));
        var retry = await reader.SyncAsync(connector.Id, token);
        Assert.Equal("completed", retry.Status);
        Assert.Equal(1, retry.Imported);
        Assert.Equal(0, retry.Updated);
        Assert.Equal(prefix == "first" ? 0 : 1, retry.Unchanged);
        Assert.Equal(1, retry.Missing);
        var file = await data.ConnectorFiles.AsNoTracking().SingleAsync(row => row.RelativePath == "b.txt", token);
        var document = await content.Documents.AsNoTracking().SingleAsync(row => row.FileName == "b.txt", token);
        Assert.Equal(document.Id, file.DocumentId);
        Assert.Equal(1, document.Version);
        Assert.Equal(document.Version, file.DocumentVersion);
        var afterRetry = await reader.HistoryAsync(connector.Id, token);
        Assert.Equal(result, Assert.Single(afterRetry, row => row.Id == result.Id));
    }
}
