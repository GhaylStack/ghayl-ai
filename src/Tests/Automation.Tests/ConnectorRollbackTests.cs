using GhaylAI.Modules.Automation.Data;
using GhaylAI.Modules.Automation.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Automation.Tests;

public sealed class ConnectorRollbackTests
{
    [Fact]
    public void An_entry_is_required()
    {
        Assert.Throws<ArgumentNullException>("entry", () => ConnectorRollback.PreserveProgress(null!));
    }

    [Theory]
    [InlineData(EntityState.Detached)]
    [InlineData(EntityState.Added)]
    [InlineData(EntityState.Deleted)]
    public void Recovery_cannot_attach_a_row_or_override_its_lifetime(EntityState state)
    {
        using var fixture = new AutomationFailureFixture();
        var context = fixture.Get<AutomationDbContext>();
        var entry = context.Entry(NewSync());
        entry.State = state;
        Assert.Throws<InvalidOperationException>(() => ConnectorRollback.PreserveProgress(entry));
        Assert.Equal(state, entry.State);
        Assert.DoesNotContain(entry.Properties, property => property.IsModified);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recovery_marks_only_the_five_progress_columns_and_preserves_pending_work(bool pending)
    {
        using var fixture = new AutomationFailureFixture();
        var context = fixture.Get<AutomationDbContext>();
        var row = NewSync();
        var entry = context.Attach(row);
        var bystander = context.Attach(NewSync());
        if (pending)
        {
            row.ErrorCode = "pending";
            context.ChangeTracker.DetectChanges();
        }

        Assert.Equal(pending ? EntityState.Modified : EntityState.Unchanged, entry.State);
        var originals = entry.OriginalValues.Clone();
        var values = entry.CurrentValues.Clone();
        string[] progress = [nameof(row.FailedRelativePath), nameof(row.Imported), nameof(row.Updated),
            nameof(row.Unchanged), nameof(row.Missing)];
        for (int attempt = 0; attempt < 2; attempt++)
        {
            ConnectorRollback.PreserveProgress(entry);
            context.ChangeTracker.DetectChanges();
            Assert.Equal(EntityState.Modified, entry.State);
            foreach (var property in entry.Properties)
            {
                var name = property.Metadata.Name;
                Assert.Equal(values[name], property.CurrentValue);
                Assert.Equal(originals[name], property.OriginalValue);
                var expected = progress.Contains(name, StringComparer.Ordinal) ||
                    (pending && name == nameof(row.ErrorCode));
                Assert.Equal(expected, property.IsModified);
            }
            Assert.Equal(EntityState.Unchanged, bystander.State);
        }
    }

    private static ConnectorSync NewSync() => new()
    {
        ConnectorId = Guid.NewGuid(),
        TenantId = AutomationFailureFixture.Tenant,
        FailedRelativePath = "next.txt",
        Imported = 3,
        Updated = 1,
        Unchanged = 2,
        Missing = 1
    };
}
