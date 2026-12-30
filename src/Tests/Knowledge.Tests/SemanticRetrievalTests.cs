using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Localization;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class SemanticRetrievalTests
{
    [Fact]
    public async Task Semantic_ranking_can_retrieve_English_evidence_for_Arabic_query_without_keyword_overlap()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests are approved within three business days.");
        await KnowledgeTestDatabase.Documents(db, owner).AddTextAsync(collection,
            new("Network policy", "Network switches are replaced every five years."), CancellationToken.None);
        var caller = KnowledgeTestDatabase.Caller("tenant-a", owner);
        var access = new KnowledgeAccess(db, caller);
        var lexical = await new LexicalKnowledgeRetriever(db, access).RetrieveAsync(new("كم يوما تستغرق الموافقة على طلب الإجازة؟", collection), CancellationToken.None);
        lexical.ShouldBeEmpty();
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings();
        var semantic = new HybridKnowledgeRetriever(db, access, embeddings, cache, Settings());
        var result = await semantic.RetrieveAsync(new("كم يوما تستغرق الموافقة على طلب الإجازة؟", collection), CancellationToken.None);
        result.Single().Quote.ShouldContain("three business days");
        result.Single().Score.ShouldBe(1);
        semantic.Mode.ShouldBe("semantic");
    }

    [Fact]
    public async Task Unauthorized_and_foreign_tenant_text_never_reaches_embedding_client()
    {
        using var fixture = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        using (var foreign = fixture.Create("tenant-b"))
            await KnowledgeTestDatabase.SeedAsync(foreign, reader, "FOREIGN SECRET Annual leave 99 days.", "tenant");
        using var db = fixture.Create("tenant-a");
        await KnowledgeTestDatabase.SeedAsync(db, owner, "PRIVATE SECRET Annual leave 88 days.");
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests are approved within three business days.", "tenant");
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings();
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", reader)),
            embeddings, cache, Settings());
        var result = await retriever.RetrieveAsync(new("مدة الإجازة"), CancellationToken.None);
        result.Single().Quote.ShouldNotContain("SECRET");
        embeddings.Passages.ShouldHaveSingleItem();
        embeddings.Passages.Single().ShouldNotContain("SECRET");
    }

    [Fact]
    public async Task Warm_cache_does_not_bypass_revoked_membership()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid(), reader = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.", reader: reader);
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings();
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", reader)),
            embeddings, cache, Settings());
        (await retriever.RetrieveAsync(new("الإجازة"), CancellationToken.None)).ShouldHaveSingleItem();
        db.Members.Remove(await db.Members.SingleAsync());
        await db.SaveChangesAsync();
        (await retriever.RetrieveAsync(new("الإجازة"), CancellationToken.None)).ShouldBeEmpty();
        embeddings.Passages.ShouldHaveSingleItem();
        embeddings.QueryCount.ShouldBe(1);
    }

    [Fact]
    public async Task Replacing_document_does_not_reuse_previous_revision_vector_or_quote()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave allowance is seven days.");
        var document = await db.Documents.SingleAsync();
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings();
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            embeddings, cache, Settings());
        (await retriever.RetrieveAsync(new("الإجازة"), CancellationToken.None)).Single().DocumentVersion.ShouldBe(1);
        await KnowledgeTestDatabase.Documents(db, owner).AddTextAsync(collection,
            new("Leave policy", "Annual leave allowance is nine days.", document.Id), CancellationToken.None);
        var result = await retriever.RetrieveAsync(new("الإجازة"), CancellationToken.None);
        result.Single().DocumentVersion.ShouldBe(2);
        result.Single().Quote.ShouldContain("nine days");
        result.Single().Quote.ShouldNotContain("seven days");
        embeddings.Passages.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Revocation_during_cold_embedding_is_rechecked_before_returning_quotes()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid(), reader = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.", reader: reader);
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings
        {
            BeforePassage = async () =>
            {
                db.Members.Remove(await db.Members.SingleAsync());
                await db.SaveChangesAsync();
            },
        };
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", reader)),
            embeddings, cache, Settings());
        (await retriever.RetrieveAsync(new("الإجازة"), CancellationToken.None)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Candidate_limit_fails_before_embedding_any_document_or_query()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.");
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests take three days.");
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings();
        var settings = Settings();
        settings.Value.Retrieval.MaxSemanticCandidates = 1;
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            embeddings, cache, settings);
        var exception = await Should.ThrowAsync<CustomException>(() => retriever.RetrieveAsync(new("الإجازة"), CancellationToken.None));
        exception.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        embeddings.QueryCount.ShouldBe(0);
        embeddings.Passages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Provider_failure_is_explicit_and_lexical_remains_separately_selectable()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.");
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings { Unavailable = true };
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            embeddings, cache, Settings());
        var exception = await Should.ThrowAsync<CustomException>(() => retriever.RetrieveAsync(new("annual leave"), CancellationToken.None));
        exception.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var result = await retriever.RetrieveAsync(new("annual leave", Mode: "lexical"), CancellationToken.None);
        result.ShouldHaveSingleItem();
        embeddings.QueryCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(601)]
    public async Task Invalid_semantic_deadline_fails_before_embedding_but_lexical_remains_available(int seconds)
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.");
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings();
        var settings = Settings();
        settings.Value.Retrieval.SemanticTimeoutSeconds = seconds;
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            embeddings, cache, settings);
        var ct = TestContext.Current.CancellationToken;
        var error = await Should.ThrowAsync<CustomException>(() => retriever.RetrieveAsync(new("annual leave"), ct));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        embeddings.QueryCount.ShouldBe(0);
        (await retriever.RetrieveAsync(new("annual leave", Mode: "lexical"), ct)).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("semantic")]
    [InlineData("hybrid")]
    public async Task Whole_search_deadline_returns_explicit_unavailable_instead_of_partial_results(string mode)
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.");
        using var cache = new KnowledgeEmbeddingCache();
        var embeddings = new FakeEmbeddings
        {
            DuringPassage = ct => Task.Delay(Timeout.InfiniteTimeSpan, ct),
        };
        var settings = Settings();
        settings.Value.Retrieval.SemanticTimeoutSeconds = 1;
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            embeddings, cache, settings);
        var ct = TestContext.Current.CancellationToken;
        var error = await Should.ThrowAsync<CustomException>(() => retriever.RetrieveAsync(new("annual leave", Mode: mode), ct));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        error.MessageKey.ShouldBe("The semantic search timed out. Select a smaller collection, use lexical search, or retry.");
        (await retriever.RetrieveAsync(new("annual leave", Mode: "lexical"), ct)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Caller_cancellation_during_cold_embedding_propagates_without_timeout_translation()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests require approval.");
        using var cache = new KnowledgeEmbeddingCache();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var embeddings = new FakeEmbeddings
        {
            DuringPassage = ct =>
            {
                entered.TrySetResult(true);
                return Task.Delay(Timeout.InfiniteTimeSpan, ct);
            },
        };
        var retriever = new HybridKnowledgeRetriever(db, new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner)),
            embeddings, cache, Settings());
        var ct = TestContext.Current.CancellationToken;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pending = retriever.RetrieveAsync(new("annual leave"), cancel.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), ct));
        }
        finally
        {
            await cancel.CancelAsync();
            // Drain the operation before disposing its resources, even if the entry wait failed.
            try { await pending; }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                // Cancellation is the expected terminal state during cleanup.
            }
        }
        (await retriever.RetrieveAsync(new("annual leave", Mode: "lexical"), ct)).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("semantic")]
    [InlineData("hybrid")]
    [InlineData("lexical")]
    public async Task Answer_reports_the_retrieval_mode_actually_requested(string mode)
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Annual leave requests are approved within three business days.");
        using var cache = new KnowledgeEmbeddingCache();
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", owner));
        var settings = Settings();
        var retriever = new HybridKnowledgeRetriever(db, access, new FakeEmbeddings(), cache, settings);
        var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(new ChatResponse(new ChatMessage(ChatRole.Assistant,
                "{\"answer\":\"Within three business days [1].\",\"citationNumbers\":[1],\"evidenceStatus\":\"supported\"}")));
        var assistant = new KnowledgeAssistant(db, access, retriever, model, settings, TimeProvider.System);
        var answer = await assistant.AskAsync(new("annual leave approval", Language: "en", RetrievalMode: mode), CancellationToken.None);
        answer.Refused.ShouldBeFalse();
        answer.RetrievalMode.ShouldBe(mode);
    }

    [Theory]
    [InlineData("automatic")]
    [InlineData("SEMANTIC")]
    [InlineData("")]
    public void Invalid_retrieval_modes_are_rejected(string mode) =>
        Should.Throw<CustomException>(() => HybridKnowledgeRetriever.ResolveMode(mode, "lexical"));

    private static IOptions<KnowledgeOptions> Settings() => Options.Create(new KnowledgeOptions
    {
        Retrieval = new RetrievalOptions { Mode = "semantic" },
    });

    private sealed class FakeEmbeddings : IKnowledgeEmbeddingClient
    {
        public string CacheIdentity => "test-embedding-1";
        public List<string> Passages { get; } = [];
        public int QueryCount { get; private set; }
        public bool Unavailable { get; init; }
        public Func<Task>? BeforePassage { get; init; }
        public Func<CancellationToken, Task>? DuringPassage { get; init; }

        public Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken)
        {
            QueryCount++;
            if (Unavailable)
                throw new CustomException("Test embedding unavailable.", [], HttpStatusCode.ServiceUnavailable)
                    .Localized<KnowledgeResources>("Test embedding unavailable.");
            return Task.FromResult<float[]>([1, 0]);
        }

        public async Task<IReadOnlyList<float[]>> EmbedPassageAsync(string passage, CancellationToken cancellationToken)
        {
            Passages.Add(passage);
            if (BeforePassage is not null) await BeforePassage();
            if (DuringPassage is not null) await DuringPassage(cancellationToken);
            return [passage.Contains("Annual leave", StringComparison.Ordinal) ? new float[] { 1, 0 } : new float[] { 0, 1 }];
        }

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(!Unavailable);
    }
}
