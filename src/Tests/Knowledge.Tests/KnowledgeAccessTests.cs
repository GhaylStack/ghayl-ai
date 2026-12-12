using System.Text;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class KnowledgeAccessTests
{
    private const string Evidence = "Records retention is 7 years. The records manager authorizes disposal.";

    [Fact]
    public async Task Tenant_visibility_never_crosses_institutions()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using (var first = database.Create("tenant-a")) await KnowledgeTestDatabase.SeedAsync(first, owner, Evidence, "tenant");
        await using var second = database.Create("tenant-b");
        var access = new KnowledgeAccess(second, KnowledgeTestDatabase.Caller("tenant-b", owner));
        (await new LexicalKnowledgeRetriever(second, access).RetrieveAsync(new("records retention"), CancellationToken.None)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Caller_tenant_mismatch_fails_closed()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-b", Guid.NewGuid()));
        await Should.ThrowAsync<ForbiddenException>(() => new LexicalKnowledgeRetriever(db, access).RetrieveAsync(new("records"), CancellationToken.None));
    }

    [Fact]
    public async Task Private_collection_and_source_are_hidden_from_unlisted_user()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        await KnowledgeTestDatabase.SeedAsync(db, owner, Evidence);
        Guid doc = await db.Documents.Select(d => d.Id).SingleAsync();
        Guid stranger = Guid.NewGuid();
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", stranger));
        (await new LexicalKnowledgeRetriever(db, access).RetrieveAsync(new("records retention"), CancellationToken.None)).ShouldBeEmpty();
        await Should.ThrowAsync<NotFoundException>(() => KnowledgeTestDatabase.Documents(db, stranger).ReadAsync(doc, null, CancellationToken.None));
    }

    [Fact]
    public async Task Revoking_a_grant_removes_search_and_source_access_without_cache_delay()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid collection;
        await using (var seed = database.Create("tenant-a")) collection = await KnowledgeTestDatabase.SeedAsync(seed, owner, Evidence, reader: reader);
        await using var view = database.Create("tenant-a");
        var retriever = new LexicalKnowledgeRetriever(view, new KnowledgeAccess(view, KnowledgeTestDatabase.Caller("tenant-a", reader)));
        var found = await retriever.RetrieveAsync(new("records retention"), CancellationToken.None);
        found.Count.ShouldBe(1);
        await using (var admin = database.Create("tenant-a"))
            await KnowledgeTestDatabase.Collections(admin, owner).UpdateAsync(collection, new("Policies", AllowedUserIds: [], Revision: 1), CancellationToken.None);
        (await retriever.RetrieveAsync(new("records retention"), CancellationToken.None)).ShouldBeEmpty();
        await Should.ThrowAsync<NotFoundException>(() => KnowledgeTestDatabase.Documents(view, reader).ReadAsync(found[0].DocumentId, null, CancellationToken.None));
    }

    [Fact]
    public async Task Reader_cannot_modify_collection_or_delete_documents()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, Evidence, reader: reader);
        Guid document = await db.Documents.Select(d => d.Id).SingleAsync();
        await Should.ThrowAsync<ForbiddenException>(() => KnowledgeTestDatabase.Collections(db, reader).UpdateAsync(collection, new("Stolen", Revision: 1), CancellationToken.None));
        await Should.ThrowAsync<ForbiddenException>(() => KnowledgeTestDatabase.Documents(db, reader).DeleteAsync(document, CancellationToken.None));
    }

    [Fact]
    public async Task Keeping_a_member_during_update_does_not_duplicate_unique_grants()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, Evidence, reader: reader);
        var result = await KnowledgeTestDatabase.Collections(db, owner).UpdateAsync(collection,
            new("Renamed", AllowedUserIds: [reader], Revision: 1), CancellationToken.None);
        result.AllowedUserIds.ShouldBe([reader]);
        result.Revision.ShouldBe(2);
    }

    [Fact]
    public async Task Replacing_a_document_invalidates_old_citations_and_removes_old_text()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, Evidence);
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner));
        var retriever = new LexicalKnowledgeRetriever(db, access);
        var before = (await retriever.RetrieveAsync(new("records retention"), CancellationToken.None)).Single();
        var after = await KnowledgeTestDatabase.Documents(db, owner).AddTextAsync(collection,
            new("Updated", "Records retention is 10 years.", before.DocumentId), CancellationToken.None);
        after.Version.ShouldBe(2);
        (await access.CanReadCitationAsync(before.DocumentId, before.DocumentVersion, before.ChunkId, CancellationToken.None)).ShouldBeFalse();
        (await retriever.RetrieveAsync(new("records retention"), CancellationToken.None)).Single().Quote.ShouldContain("10 years");
        await Should.ThrowAsync<NotFoundException>(() => KnowledgeTestDatabase.Documents(db, owner).ReadAsync(before.DocumentId, 1, CancellationToken.None));
    }

    [Fact]
    public async Task Deletion_removes_chunks_and_cannot_be_bypassed_by_direct_source_id()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        await KnowledgeTestDatabase.SeedAsync(db, owner, Evidence);
        Guid document = await db.Documents.Select(d => d.Id).SingleAsync();
        await KnowledgeTestDatabase.Documents(db, owner).DeleteAsync(document, CancellationToken.None);
        (await db.Chunks.CountAsync()).ShouldBe(0);
        await Should.ThrowAsync<NotFoundException>(() => KnowledgeTestDatabase.Documents(db, owner).ReadAsync(document, null, CancellationToken.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Matching_expected_version_publishes_next_version(bool upload)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, Evidence);
        Guid document = await db.Documents.Select(d => d.Id).SingleAsync();
        var documents = KnowledgeTestDatabase.Documents(db, owner);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("Records retention is 10 years."));
        var updated = upload
            ? await documents.UploadAsync(collection, input, "replacement.txt", "Current policy", document, 1, CancellationToken.None)
            : await documents.AddTextAsync(collection, new("Current policy", "Records retention is 10 years.", document, 1), CancellationToken.None);
        updated.Version.ShouldBe(2);
        var detail = await documents.ReadAsync(document, 2, CancellationToken.None);
        detail.Sections.Single().Text.ShouldBe("Records retention is 10 years.");
    }
}

