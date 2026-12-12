using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Contracts;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class OwnerOnlyImportTests
{
    private static readonly TextDocumentRequest Sample = new("Private copy", "Synthetic archive policy.");

    [Fact]
    public async Task Private_import_creates_a_new_document_and_cannot_replace_another()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        var collection = await KnowledgeTestDatabase.Collections(db, owner).CreateAsync(new("Inbox"), CancellationToken.None);
        var documents = KnowledgeTestDatabase.Documents(db, owner);
        var saved = await documents.ImportOwnerOnlyTextAsync(collection.Id, collection.Revision, Sample, CancellationToken.None);
        saved.Version.ShouldBe(1);
        await Should.ThrowAsync<CustomException>(() => documents.ImportOwnerOnlyTextAsync(collection.Id, collection.Revision,
            Sample with { DocumentId = saved.Id, ExpectedVersion = 1 }, CancellationToken.None));
        (await db.Documents.SingleAsync()).Version.ShouldBe(1);
    }

    [Theory]
    [InlineData("tenant", false)]
    [InlineData("private", true)]
    [InlineData("private", false)]
    public async Task Previously_tracked_private_destination_is_rechecked_after_an_independent_edit(string visibility, bool addMember)
    {
        using var database = new KnowledgeTestDatabase();
        await using var first = database.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        var collection = await KnowledgeTestDatabase.Collections(first, owner).CreateAsync(new("Inbox"), CancellationToken.None);
        await using var second = database.Create("tenant-a");
        Guid member = Guid.NewGuid();
        var edited = await KnowledgeTestDatabase.Collections(second, owner).UpdateAsync(collection.Id,
            new("Updated", Visibility: visibility, AllowedUserIds: addMember ? [member] : [], Revision: collection.Revision), CancellationToken.None);

        var documents = KnowledgeTestDatabase.Documents(first, owner);
        await Should.ThrowAsync<CustomException>(() =>
            documents.ImportOwnerOnlyTextAsync(collection.Id, collection.Revision, Sample, CancellationToken.None));
        if (addMember || visibility == "tenant")
        {
            await Should.ThrowAsync<CustomException>(() =>
                documents.ImportOwnerOnlyTextAsync(collection.Id, edited.Revision, Sample, CancellationToken.None));
            await Should.ThrowAsync<ForbiddenException>(() => KnowledgeTestDatabase.Documents(second, member)
                .ImportOwnerOnlyTextAsync(collection.Id, edited.Revision, Sample, CancellationToken.None));
        }
        await first.SaveChangesAsync();
        (await second.Documents.CountAsync()).ShouldBe(0);
    }
}
