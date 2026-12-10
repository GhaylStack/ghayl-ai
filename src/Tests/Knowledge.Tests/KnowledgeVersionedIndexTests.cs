using System.Net;
using System.Text;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Modules.Identity.Contracts.DTOs;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Domain;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class KnowledgeVersionedIndexTests
{
    [Theory]
    [InlineData('c', 2)]
    [InlineData('a', 3)]
    public async Task Staging_rejects_a_changed_reviewed_slot_before_contacting_the_provider(char previousArtifact, int previousDimensions)
    {
        using var fixture = new KnowledgeTestDatabase();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        using var previous = new IndexRuntime(previousArtifact, previousDimensions);
        var reviewed = (await previous.Operations(db, owner).StatusAsync(CancellationToken.None))
            .ConfiguredProfiles.Single(profile => profile.Slot == "primary");
        using var current = new IndexRuntime();
        var operations = current.Operations(db, owner);
        var stale = await Should.ThrowAsync<CustomException>(() => operations.BeginAsync(
            reviewed.Slot, reviewed.ArtifactSha256, reviewed.Dimensions, CancellationToken.None));
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        current.Handler.RequestCount.ShouldBe(0);
        (await db.IndexGenerations.AnyAsync()).ShouldBeFalse();

        var refreshed = (await operations.StatusAsync(CancellationToken.None))
            .ConfiguredProfiles.Single(profile => profile.Slot == "primary");
        var id = await operations.BeginAsync(refreshed.Slot, refreshed.ArtifactSha256, refreshed.Dimensions, CancellationToken.None);
        var staged = await db.IndexGenerations.SingleAsync(row => row.Id == id);
        staged.ArtifactSha256.ShouldBe(refreshed.ArtifactSha256);
        staged.Dimensions.ShouldBe(refreshed.Dimensions);
    }

    [Fact]
    public async Task Stage_activate_and_rollback_keep_distinct_embedding_spaces_and_current_sources()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var runtime = new IndexRuntime();
        using var cache = new KnowledgeEmbeddingCache();
        Guid owner = Guid.NewGuid();
        Guid collection;
        Guid first;
        Guid second;
        Guid document;
        using (var db = fixture.Create("tenant-a"))
        {
            collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Synthetic original revision.");
            document = await db.Documents.Select(row => row.Id).SingleAsync();
            var operations = runtime.Operations(db, owner);
            first = await operations.BeginAsync("primary", CancellationToken.None);
            var incomplete = await Should.ThrowAsync<CustomException>(() => operations.SwitchAsync(first, null, false, CancellationToken.None));
            incomplete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await operations.AdvanceAsync(first, CancellationToken.None)).ShouldBe(1);
            await operations.SwitchAsync(first, null, false, CancellationToken.None);
            second = await operations.BeginAsync("candidate", CancellationToken.None);
            (await operations.AdvanceAsync(second, CancellationToken.None)).ShouldBe(1);
            (await operations.StatusAsync(CancellationToken.None)).ActiveGenerationId.ShouldBe(first);
        }

        using (var db = fixture.Create("tenant-a"))
        {
            var operations = runtime.Operations(db, owner);
            var retriever = runtime.Retriever(db, owner, cache);
            await operations.SwitchAsync(second, first, false, CancellationToken.None);
            runtime.Handler.Passages.Clear();
            (await retriever.RetrieveAsync(new("original", collection), CancellationToken.None)).Single().Quote.ShouldContain("original");
            runtime.Handler.LastEmbeddingPort.ShouldBe(8102);
            runtime.Handler.Passages.ShouldBeEmpty();

            var stale = await Should.ThrowAsync<CustomException>(() => operations.SwitchAsync(first, first, true, CancellationToken.None));
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);

            await using var replacement = new MemoryStream(Encoding.UTF8.GetBytes("Synthetic replacement revision."));
            await KnowledgeTestDatabase.Documents(db, owner).UploadAsync(collection, replacement, "replacement.txt", "Replacement",
                document, CancellationToken.None);
            (await db.IndexPassages.CountAsync()).ShouldBe(0);
            (await retriever.RetrieveAsync(new("replacement", collection), CancellationToken.None)).Single().Quote.ShouldContain("replacement");
            runtime.Handler.LastEmbeddingPort.ShouldBe(8102);
            runtime.Handler.Passages.ShouldHaveSingleItem();

            var staleCorpus = await Should.ThrowAsync<CustomException>(() => operations.SwitchAsync(first, second, true, CancellationToken.None));
            staleCorpus.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await operations.AdvanceAsync(first, CancellationToken.None)).ShouldBe(1);
            await operations.SwitchAsync(first, second, true, CancellationToken.None);
            (await retriever.RetrieveAsync(new("replacement", collection), CancellationToken.None)).Single().Quote.ShouldContain("replacement");
            runtime.Handler.LastEmbeddingPort.ShouldBe(8101);

            await KnowledgeTestDatabase.Documents(db, owner).DeleteAsync(document, CancellationToken.None);
            (await db.IndexPassages.CountAsync()).ShouldBe(0);
            await operations.DeleteInactiveAsync(second, CancellationToken.None);
            (await operations.StatusAsync(CancellationToken.None)).Generations.ShouldHaveSingleItem();
        }
    }

    [Fact]
    public async Task Tenant_and_operator_boundaries_and_live_grants_are_independent_of_the_index()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var runtime = new IndexRuntime();
        using var cache = new KnowledgeEmbeddingCache();
        Guid owner = Guid.NewGuid(), reader = Guid.NewGuid();
        Guid id;
        using (var db = fixture.Create("tenant-a"))
        {
            await KnowledgeTestDatabase.SeedAsync(db, owner, "Synthetic permitted policy.", reader: reader);
            var operations = runtime.Operations(db, owner);
            id = await operations.BeginAsync("primary", CancellationToken.None);
            await operations.AdvanceAsync(id, CancellationToken.None);
            await operations.SwitchAsync(id, null, false, CancellationToken.None);
        }

        using (var db = fixture.Create("tenant-b"))
        {
            var foreign = runtime.Operations(db, reader);
            (await foreign.StatusAsync(CancellationToken.None)).Generations.ShouldBeEmpty();
            await Should.ThrowAsync<NotFoundException>(() => foreign.AdvanceAsync(id, CancellationToken.None));
        }

        using (var db = fixture.Create("tenant-a"))
        {
            var basic = runtime.Operations(db, reader, admin: false);
            await Should.ThrowAsync<ForbiddenException>(() => basic.StatusAsync(CancellationToken.None));
            var staleAdmin = runtime.Operations(db, reader, currentAdmin: false);
            await Should.ThrowAsync<ForbiddenException>(() => staleAdmin.StatusAsync(CancellationToken.None));
            var inheritedAdmin = runtime.Operations(db, reader, currentAdmin: false, groupAdmin: true);
            (await inheritedAdmin.StatusAsync(CancellationToken.None)).ActiveGenerationId.ShouldBe(id);
            var retriever = runtime.Retriever(db, reader, cache);
            (await retriever.RetrieveAsync(new("policy"), CancellationToken.None)).ShouldHaveSingleItem();
            db.Members.Remove(await db.Members.SingleAsync());
            await db.SaveChangesAsync();
            (await retriever.RetrieveAsync(new("policy"), CancellationToken.None)).ShouldBeEmpty();
            (await db.IndexPassages.CountAsync()).ShouldBe(1);
        }
    }

    [Fact]
    public async Task Wrong_model_stops_an_active_index_without_sending_passages_or_query()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var runtime = new IndexRuntime();
        using var cache = new KnowledgeEmbeddingCache();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Synthetic source.");
        var operations = runtime.Operations(db, owner);
        var id = await operations.BeginAsync("primary", CancellationToken.None);
        await operations.AdvanceAsync(id, CancellationToken.None);
        await operations.SwitchAsync(id, null, false, CancellationToken.None);
        runtime.Handler.ModelMismatch = true;
        runtime.Handler.LastEmbeddingPort = 0;

        var error = await Should.ThrowAsync<CustomException>(() =>
            runtime.Retriever(db, owner, cache).RetrieveAsync(new("source"), CancellationToken.None));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        runtime.Handler.LastEmbeddingPort.ShouldBe(0);
        (await operations.StatusAsync(CancellationToken.None)).ActiveGenerationId.ShouldBe(id);
    }

    [Fact]
    public async Task Batch_never_persists_vectors_for_a_source_deleted_while_embedding()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var runtime = new IndexRuntime();
        using var builderDb = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(builderDb, owner, "Synthetic erased source.");
        Guid document = await builderDb.Documents.Select(row => row.Id).SingleAsync();
        var operations = runtime.Operations(builderDb, owner);
        var generation = await operations.BeginAsync("primary", CancellationToken.None);
        var receivedPassage = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseProvider = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        runtime.Handler.OnPassage = async ct =>
        {
            receivedPassage.TrySetResult();
            await releaseProvider.Task.WaitAsync(ct);
        };
        var batch = operations.AdvanceAsync(generation, CancellationToken.None);
        try
        {
            await receivedPassage.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var writerDb = fixture.Create("tenant-a");
            await KnowledgeTestDatabase.Documents(writerDb, owner).DeleteAsync(document, CancellationToken.None);
        }
        finally
        {
            releaseProvider.TrySetResult();
        }

        (await batch).ShouldBe(0);
        (await builderDb.IndexPassages.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Advance_checks_corpus_growth_before_contacting_the_provider()
    {
        using var fixture = new KnowledgeTestDatabase();
        using var runtime = new IndexRuntime();
        using var db = fixture.Create("tenant-a");
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "Synthetic initial source for index capacity.");
        var operations = runtime.Operations(db, owner);
        var generation = await operations.BeginAsync("primary", CancellationToken.None);
        var document = await db.Documents.SingleAsync();
        db.Chunks.AddRange(Enumerable.Range(1, 512).Select(ordinal => new KnowledgeChunk
        {
            TenantId = "tenant-a", DocumentId = document.Id, DocumentVersion = document.Version,
            Ordinal = ordinal, Text = "Synthetic capacity fixture.",
        }));
        await db.SaveChangesAsync();
        int probes = runtime.Handler.ModelProbes;

        var error = await Should.ThrowAsync<CustomException>(
            () => operations.AdvanceAsync(generation, CancellationToken.None));
        error.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        runtime.Handler.ModelProbes.ShouldBe(probes);
        runtime.Handler.Passages.ShouldBeEmpty();
        (await db.IndexPassages.CountAsync()).ShouldBe(0);
    }

    public static bool PostgresEnabled =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GHAYL_INDEX_TEST_CONNECTION"));

    [Fact(SkipUnless = nameof(PostgresEnabled), Skip = "Set GHAYL_INDEX_TEST_CONNECTION for a migrated disposable PostgreSQL database.")]
    public async Task Competing_postgres_switches_can_only_publish_one_generation_from_the_same_head()
    {
        string connection = Environment.GetEnvironmentVariable("GHAYL_INDEX_TEST_CONNECTION")!;
        using var runtime = new IndexRuntime();
        await using var setupDb = KnowledgeTestDatabase.CreatePostgres(connection);
        Guid owner = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(setupDb, owner, "Synthetic concurrent switch source.");
        var setup = runtime.Operations(setupDb, owner);
        var first = await setup.BeginAsync("primary", CancellationToken.None);
        await setup.AdvanceAsync(first, CancellationToken.None);
        await setup.SwitchAsync(first, null, false, CancellationToken.None);
        var active = await setup.BeginAsync("candidate", CancellationToken.None);
        await setup.AdvanceAsync(active, CancellationToken.None);
        await setup.SwitchAsync(active, first, false, CancellationToken.None);
        var staged = await setup.BeginAsync("primary", CancellationToken.None);
        await setup.AdvanceAsync(staged, CancellationToken.None);

        await using var activatingDb = KnowledgeTestDatabase.CreatePostgres(connection);
        await using var rollbackDb = KnowledgeTestDatabase.CreatePostgres(connection);
        var results = await Task.WhenAll(
            TrySwitchAsync(runtime.Operations(activatingDb, owner), staged, active, false),
            TrySwitchAsync(runtime.Operations(rollbackDb, owner), first, active, true));
        results.Count(won => won).ShouldBe(1);
        var status = await setup.StatusAsync(CancellationToken.None);
        status.ActiveGenerationId.ShouldBe(results[0] ? staged : first);

        using var cache = new KnowledgeEmbeddingCache();
        runtime.Handler.Passages.Clear();
        var matches = await runtime.Retriever(setupDb, owner, cache).RetrieveAsync(new("concurrent switch"), CancellationToken.None);
        matches.Single().Quote.ShouldContain("concurrent switch");
        runtime.Handler.Passages.ShouldBeEmpty();
    }

    private static async Task<bool> TrySwitchAsync(KnowledgeIndexOperations operations, Guid target, Guid active, bool rollback)
    {
        try
        {
            await operations.SwitchAsync(target, active, rollback, CancellationToken.None);
            return true;
        }
        catch (CustomException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    private sealed class IndexRuntime : IDisposable
    {
        private readonly HttpClient _http;
        private readonly KnowledgeIndexProfiles _profiles;
        private readonly KnowledgeIndexAdmission _admission = new();
        private readonly IOptions<KnowledgeOptions> _options;

        internal IndexRuntime(char primaryArtifact = 'a', int primaryDimensions = 2)
        {
            _http = new HttpClient(Handler);
            var factory = Substitute.For<IHttpClientFactory>();
            factory.CreateClient(KnowledgeIndexProfiles.HttpClientName).Returns(_http);
            _options = Options.Create(new KnowledgeOptions
            {
                Retrieval = new RetrievalOptions { Mode = "semantic" },
                Embedding = Profile(8101, primaryArtifact, primaryDimensions),
                IndexCandidateEmbedding = Profile(8102, 'b', 3),
            });
            _profiles = new KnowledgeIndexProfiles(factory, _options);
        }

        internal IndexHandler Handler { get; } = new();

        private static EmbeddingOptions Profile(int port, char character, int dimensions)
        {
            string sha = new(character, 64);
            return new() { Endpoint = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", port, "v1").Uri, Model = "ghayl-embed-" + sha,
                ModelArtifactSha256 = sha, Dimensions = dimensions };
        }

        internal KnowledgeIndexOperations Operations(KnowledgeDbContext db, Guid actor, bool admin = true,
            bool currentAdmin = true, bool groupAdmin = false)
        {
            var caller = KnowledgeTestDatabase.Caller(db.TenantInfo!.Id, actor);
            caller.IsInRole(RoleConstants.Admin).Returns(admin);
            var userRoles = Substitute.For<IUserRoleService>();
            userRoles.GetUserRolesAsync(actor.ToString(), Arg.Any<CancellationToken>())
                .Returns(new List<UserRoleDto> { new() { RoleName = RoleConstants.Admin, Enabled = currentAdmin } });
            var groupRoles = Substitute.For<IGroupRoleService>();
            groupRoles.GetUserGroupRolesAsync(actor.ToString(), Arg.Any<CancellationToken>())
                .Returns(groupAdmin ? new[] { RoleConstants.Admin } : Array.Empty<string>());
            return new(db, new KnowledgeAccess(db, caller), userRoles, groupRoles, _profiles, _admission, TimeProvider.System);
        }

        internal HybridKnowledgeRetriever Retriever(KnowledgeDbContext db, Guid actor, KnowledgeEmbeddingCache cache)
        {
            var caller = KnowledgeTestDatabase.Caller(db.TenantInfo!.Id, actor);
            return new(db, new KnowledgeAccess(db, caller), new LocalEmbeddingClient(_http, _options), cache, _options, _profiles);
        }

        public void Dispose()
        {
            _admission.Dispose();
            _http.Dispose();
        }
    }

    private sealed class IndexHandler : HttpMessageHandler
    {
        private int _modelProbes;
        private int _requestCount;
        internal int RequestCount => Volatile.Read(ref _requestCount);

        internal Func<CancellationToken, Task>? OnPassage { get; set; }
        internal bool ModelMismatch { get; set; }
        internal int ModelProbes => Volatile.Read(ref _modelProbes);
        internal int LastEmbeddingPort { get; set; }
        internal List<string> Passages { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requestCount);
            var endpoint = request.RequestUri!;
            bool primary = endpoint.Port == 8101;
            string alias = "ghayl-embed-" + new string(primary ? 'a' : 'b', 64);
            switch (endpoint.AbsolutePath)
            {
                case "/v1/models":
                    Interlocked.Increment(ref _modelProbes);
                    return Json(JsonSerializer.Serialize(new { data = new[] { new { id = ModelMismatch ? "unrelated" : alias } } }));
                case "/tokenize":
                    using (var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
                    {
                        string text = body.RootElement.GetProperty("content").GetString()!;
                        if (text.StartsWith("passage: ", StringComparison.Ordinal))
                        {
                            Passages.Add(text);
                            if (OnPassage is { } pause) await pause(cancellationToken);
                        }
                    }
                    return Json("""{"tokens":[0,1,2]}""");
                case "/v1/embeddings":
                    LastEmbeddingPort = endpoint.Port;
                    return Json(JsonSerializer.Serialize(new { model = alias, data = new[] { new { embedding = primary ? new[] { 1, 0 } : new[] { 0, 1, 0 } } } }));
                default:
                    throw new InvalidOperationException("Unexpected model request.");
            }
        }

        private static HttpResponseMessage Json(string value) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(value, Encoding.UTF8, "application/json"),
        };
    }
}