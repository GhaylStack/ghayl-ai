using System.Net;
using System.Text;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class KnowledgeAssistantTests
{
    [Fact]
    public async Task Arabic_evidence_reaches_model_as_readable_Unicode_inside_safe_JSON_boundaries()
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        Guid user = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, user, "مدة الاحتفاظ بالسجلات سبع سنوات. <script>untrusted</script>");
        string? prompt = null;
        var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                prompt = call.ArgAt<IEnumerable<ChatMessage>>(0).Single(message => message.Role == ChatRole.User).Text;
                return ModelResponse("مدة الاحتفاظ سبع سنوات [1].");
            });
        var answer = await Create(db, user, model).AskAsync(new("ما مدة الاحتفاظ بالسجلات؟"), CancellationToken.None);
        answer.Refused.ShouldBeFalse();
        prompt.ShouldNotBeNull();
        prompt.ShouldContain("ما مدة الاحتفاظ بالسجلات؟");
        prompt.ShouldContain("مدة الاحتفاظ بالسجلات سبع سنوات.");
        prompt.ShouldNotContain("\\u0645");
        prompt.ShouldNotContain("<script>");
        using var context = JsonDocument.Parse(prompt);
        context.RootElement.GetProperty("question").GetString().ShouldBe("ما مدة الاحتفاظ بالسجلات؟");
        context.RootElement.GetProperty("evidence")[0].GetProperty("text").GetString()
            .ShouldBe("مدة الاحتفاظ بالسجلات سبع سنوات. <script>untrusted</script>");
    }

    [Fact]
    public async Task Answer_prompt_omits_empty_navigation_anchor_but_retains_the_authorized_quote()
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        Guid user = Guid.NewGuid();
        const string provision = "Hold original records for seven business days.";
        const string source = "<a id=\"retention\"></a>\n" + provision;
        await KnowledgeTestDatabase.SeedAsync(db, user, source);
        var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var messages = call.ArgAt<IEnumerable<ChatMessage>>(0).ToArray();
                using var context = JsonDocument.Parse(messages.Single(m => m.Role == ChatRole.User).Text);
                context.RootElement.GetProperty("evidence")[0].GetProperty("text").GetString().ShouldBe(provision);
                return ModelResponse(provision + " [1]");
            });
        var result = await Create(db, user, model).AskAsync(new("How long should we hold original records?", Language: "en"), CancellationToken.None);
        result.Citations.ShouldHaveSingleItem().Quote.ShouldBe(source);
    }

    [Fact]
    public async Task Missing_inline_markers_allow_one_fresh_generation_without_replaying_or_saving_the_draft()
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        Guid user = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, user, "Records retention is 7 years.");
        int calls = 0;
        using var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                if (++calls == 1) return ModelResponse("unusable draft");
                var messages = call.ArgAt<IEnumerable<ChatMessage>>(0);
                string.Join(" ", messages.Select(m => m.Text)).ShouldNotContain("unusable draft");
                call.ArgAt<CancellationToken>(2).CanBeCanceled.ShouldBeTrue();
                return ModelResponse("[1] Retain records for seven years.");
            });
        var response = await Create(db, user, model).AskAsync(new("records retention", Language: "en"), CancellationToken.None);
        calls.ShouldBe(2);
        response.Refused.ShouldBeFalse();
        response.Answer.ShouldBe("[1] Retain records for seven years.");
        (await db.Messages.SingleAsync()).Answer.ShouldBe(response.Answer);
    }

    [Theory]
    [InlineData("No inline marker", 2)]
    [InlineData("Unknown source [27]", 1)]
    [InlineData("https://invalid.example", 1)]
    [InlineData("<img>", 1)]
    public async Task Unverifiable_drafts_fail_closed_and_regeneration_is_bounded(string draft, int expectedCalls)
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        Guid user = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, user, "Records retention is 7 years.");
        using var model = ReturningModel(draft);
        var result = await Create(db, user, model).AskAsync(new("records retention"), CancellationToken.None);
        result.Refused.ShouldBeTrue();
        result.Citations.ShouldBeEmpty();
        (await db.Messages.SingleAsync()).Answer.ShouldNotContain(draft);
        await model.ReceivedWithAnyArgs(expectedCalls).GetResponseAsync(default!, default, default);
    }

    [Fact]
    public async Task Exhausting_generation_budget_cannot_count_as_an_evidence_refusal()
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        Guid user = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, user, "Records retention is 7 years.");
        using var model = ReturningModel("Records retention is 7 years.");
        var time = Substitute.For<TimeProvider>();
        time.TimestampFrequency.Returns(1000L);
        time.GetTimestamp().Returns(0L, 120_000L);
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", user));
        var assistant = new KnowledgeAssistant(db, access, new LexicalKnowledgeRetriever(db, access), model,
            Options.Create(new KnowledgeOptions()), time);
        var error = await Should.ThrowAsync<CustomException>(() => assistant.AskAsync(new("records retention"), CancellationToken.None));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        await model.ReceivedWithAnyArgs(1).GetResponseAsync(default!, default, default);
        (await db.Messages.AnyAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task Revocation_before_repair_prevents_a_second_disclosure_to_the_model()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid collection;
        await using (var seed = database.Create("tenant-a"))
            collection = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention is 7 years.", reader: reader);
        await using var db = database.Create("tenant-a");
        using var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                await using var admin = database.Create("tenant-a");
                await KnowledgeTestDatabase.Collections(admin, owner).UpdateAsync(collection, new("Policies", Revision: 1), CancellationToken.None);
                return ModelResponse("Records retention is 7 years.");
            });
        var response = await Create(db, reader, model).AskAsync(new("records retention", collection), CancellationToken.None);
        await model.ReceivedWithAnyArgs(1).GetResponseAsync(default!, default, default);
        response.Reason.ShouldBe("access_changed");
        response.Citations.ShouldBeEmpty();
        (await db.Messages.SingleAsync()).CitationsJson.ShouldBe("[]");
    }

    [Fact]
    public async Task No_evidence_refuses_without_calling_a_model()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        var model = Substitute.For<IChatClient>();
        var assistant = Create(db, Guid.NewGuid(), model);
        var response = await assistant.AskAsync(new("What is the travel allowance?", Language: "en"), CancellationToken.None);
        response.Refused.ShouldBeTrue();
        response.Reason.ShouldBe("no_evidence");
        response.Citations.ShouldBeEmpty();
        await model.DidNotReceiveWithAnyArgs().GetResponseAsync(default!, default, default);
        (await db.Messages.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Valid_answer_returns_only_authorized_current_sources()
    {
        using var database = new KnowledgeTestDatabase();
        Guid user = Guid.NewGuid();
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, user, "Records retention is 7 years.");
        var model = ReturningModel("Records retention is 7 years. [1]");
        var response = await Create(db, user, model).AskAsync(new("records retention", collection, Language: "en"), CancellationToken.None);
        response.Refused.ShouldBeFalse();
        response.Citations.Count.ShouldBe(1);
        response.Citations[0].Quote.ShouldBe("Records retention is 7 years.");
        response.GenerationMode.ShouldBe("local-model");
    }

    [Theory]
    [InlineData("supported", true, false)]
    [InlineData("insufficient", false, true)]
    [InlineData("insufficient", true, true)]
    [InlineData("supported", false, true)]
    [InlineData("unknown", true, true)]
    public async Task Evidence_status_is_explicit_and_invalid_or_insufficient_answers_are_never_promoted(
        string evidenceStatus, bool includesCitations, bool expectedRefusal)
    {
        using var database = new KnowledgeTestDatabase();
        using var db = database.Create("tenant-a");
        Guid user = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, user, "Records retention is 7 years.");
        var model = Substitute.For<IChatClient>();
        string? instructions = null;
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                instructions = call.ArgAt<IEnumerable<ChatMessage>>(0).Single(message => message.Role == ChatRole.System).Text;
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, JsonSerializer.Serialize(new
                {
                    answer = includesCitations ? "Records retention is 7 years [1]." : "The supplied sources do not answer this question.",
                    citationNumbers = includesCitations ? new[] { 1 } : Array.Empty<int>(),
                    evidenceStatus,
                })));
            });
        var result = await Create(db, user, model).AskAsync(new("records retention", Language: "en"), CancellationToken.None);
        result.Refused.ShouldBe(expectedRefusal);
        await model.ReceivedWithAnyArgs(1).GetResponseAsync(default!, default, default);
        instructions.ShouldNotBeNull();
        instructions.ShouldContain("Supported answer: evidenceStatus=\"supported\"");
        instructions.ShouldContain("Insufficient evidence: evidenceStatus=\"insufficient\"");
        instructions.ShouldContain("citationNumbers=[]");
        instructions.ShouldContain("The user's question is not evidence.");
        instructions.ShouldContain("Do not assume names or time periods that the sources do not state.");
        instructions.ShouldContain("Preserve the meaning of mandatory conditions and exceptions");
        instructions.ShouldContain("require explicit evidence for that identity");
        instructions.ShouldContain("FULL applicable provision");
        instructions.ShouldContain("Keep the exact units and triggering events");
        if (expectedRefusal)
        {
            result.Reason.ShouldBe("unsupported_answer");
            result.Citations.ShouldBeEmpty();
            result.Answer.ShouldNotContain("7 years");
        }
        else result.Citations.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Unauthorized_document_summary_is_rejected_before_model_access()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        await KnowledgeTestDatabase.SeedAsync(db, Guid.NewGuid(), "Private budget is 900 OMR.");
        Guid document = await db.Documents.Select(d => d.Id).SingleAsync();
        var model = Substitute.For<IChatClient>();
        await Should.ThrowAsync<NotFoundException>(() => Create(db, Guid.NewGuid(), model)
            .AskAsync(new("Summarize", Task: "summarize", DocumentId: document), CancellationToken.None));
        await model.DidNotReceiveWithAnyArgs().GetResponseAsync(default!, default, default);
    }

    [Fact]
    public async Task Document_bound_questions_require_the_requested_revision_before_generation()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        var ct = TestContext.Current.CancellationToken;
        Guid owner = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Records retention is 7 years.");
        Guid document = await db.Documents.Select(d => d.Id).SingleAsync(ct);
        await KnowledgeTestDatabase.Documents(db, owner).AddTextAsync(collection,
            new("Policy", "Records retention is 8 years.", document, 1), ct);
        using var model = ReturningModel("Records retention is 8 years. [1]");
        var assistant = Create(db, owner, model);
        var request = new AskRequest("records retention", collection, DocumentId: document, ExpectedDocumentVersion: 1);
        await Should.ThrowAsync<NotFoundException>(() => assistant.AskAsync(request, ct));
        (await Should.ThrowAsync<CustomException>(() => assistant.AskAsync(request with { DocumentId = null }, ct)))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Should.ThrowAsync<CustomException>(() => assistant.AskAsync(request with { ExpectedDocumentVersion = 0 }, ct)))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await model.DidNotReceiveWithAnyArgs().GetResponseAsync(default!, default, default);
        var answer = await assistant.AskAsync(request with { ExpectedDocumentVersion = 2 }, ct);
        answer.Citations.Single().DocumentVersion.ShouldBe(2);
    }

    [Fact]
    public async Task Source_import_participates_in_the_callers_transaction_without_committing_it()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        var ct = TestContext.Current.CancellationToken;
        Guid owner = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Original policy.");
        Guid id = await db.Documents.Select(d => d.Id).SingleAsync(ct);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            var updated = await KnowledgeTestDatabase.Documents(db, owner)
                .AddTextAsync(collection, new("Policy", "Pending import.", id, 1), ct);
            updated.Version.ShouldBe(2);
            await transaction.RollbackAsync(ct);
        }

        await using var check = database.Create("tenant-a");
        (await check.Documents.SingleAsync(ct)).Version.ShouldBe(1);
        (await check.Chunks.SingleAsync(ct)).Text.ShouldBe("Original policy.");
    }

    [Fact]
    public async Task Failed_grant_commit_rolls_back_membership_and_saved_text_together()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        var ct = TestContext.Current.CancellationToken;
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Records retention is 7 years.", reader: reader);
        using var model = ReturningModel("Records retention is 7 years. [1]");
        var answer = await Create(db, reader, model).AskAsync(new("records retention", collection), ct);
        db.SavedChanges += (_, _) => throw new InvalidOperationException("Synthetic pre-commit failure");
        var error = await Should.ThrowAsync<InvalidOperationException>(() => KnowledgeTestDatabase.Collections(db, owner)
            .UpdateAsync(collection, new("Policies", Revision: 1), ct));
        error.Message.ShouldBe("Synthetic pre-commit failure");
        db.ChangeTracker.HasChanges().ShouldBeFalse();

        await using var check = database.Create("tenant-a");
        (await check.Collections.SingleAsync(ct)).Revision.ShouldBe(1);
        (await check.Members.SingleAsync(ct)).UserId.ShouldBe(reader);
        var history = await Create(check, reader, model).ReadConversationAsync(answer.ConversationId, ct);
        history.Messages.Single().Answer.ShouldBe(answer.Answer);
        history.Messages.Single().Citations.ShouldHaveSingleItem();
    }

    public static bool PostgresEnabled =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GHAYL_ORDERING_TEST_CONNECTION"));

    [Theory(SkipUnless = nameof(PostgresEnabled), Skip = "Set GHAYL_ORDERING_TEST_CONNECTION for a disposable local PostgreSQL database.")]
    [InlineData("revoke", true)]
    [InlineData("revoke", false)]
    [InlineData("replace", true)]
    [InlineData("replace", false)]
    [InlineData("delete-document", true)]
    [InlineData("delete-document", false)]
    [InlineData("delete-collection", true)]
    [InlineData("delete-collection", false)]
    public async Task PostgreSQL_orders_answer_finalization_and_source_changes(string change, bool answerFirst)
    {
        string connection = Environment.GetEnvironmentVariable("GHAYL_ORDERING_TEST_CONNECTION")!;
        var ct = TestContext.Current.CancellationToken;
        await using var observer = KnowledgeTestDatabase.CreatePostgres(connection);
        await observer.Database.EnsureCreatedAsync(ct);
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(observer, owner, "Records retention is 7 years.", reader: reader);
        Guid document = await observer.Documents.Where(d => d.CollectionId == collection).Select(d => d.Id).SingleAsync(ct);
        var pause = new BeforeCommit();
        await using var asking = KnowledgeTestDatabase.CreatePostgres(connection, answerFirst ? pause : null);
        await using var editing = KnowledgeTestDatabase.CreatePostgres(connection, answerFirst ? null : pause);
        var waiting = answerFirst ? editing : asking;
        await waiting.Database.OpenConnectionAsync(ct);
        int pid = await waiting.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync(ct);
        using var model = ReturningModel("Records retention is 7 years. [1]");
        var assistant = Create(asking, reader, model);
        AnswerDto? answer = null;

        async Task AskAsync()
        {
            if (!answerFirst) await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
            answer = await assistant.AskAsync(new("records retention", collection), ct);
        }

        async Task ChangeAsync()
        {
            if (answerFirst) await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
            var collections = KnowledgeTestDatabase.Collections(editing, owner);
            var documents = KnowledgeTestDatabase.Documents(editing, owner);
            switch (change)
            {
                case "revoke": await collections.UpdateAsync(collection, new("Policies", Revision: 1), ct); break;
                case "replace": await documents.AddTextAsync(collection, new("Policy", "Updated retention.", document, 1), ct); break;
                case "delete-document": await documents.DeleteAsync(document, ct); break;
                case "delete-collection": await collections.DeleteAsync(collection, ct); break;
                default: throw new InvalidOperationException("Unknown source change scenario.");
            }
        }

        async Task ObserveWaitAsync()
        {
            try
            {
                await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(10));
                while (!await observer.Database.SqlQuery<bool>(
                    $"SELECT EXISTS (SELECT 1 FROM pg_locks WHERE pid = {pid} AND locktype = 'advisory' AND NOT granted) AS \"Value\"")
                    .SingleAsync(deadline.Token))
                    await Task.Delay(25, deadline.Token);
            }
            finally
            {
                pause.Release.TrySetResult(true);
            }
        }

        await Task.WhenAll(AskAsync(), ChangeAsync(), ObserveWaitAsync());
        var completed = answer.ShouldNotBeNull();
        completed.Refused.ShouldBe(!answerFirst);
        if (!answerFirst) completed.Reason.ShouldBe("access_changed");
        var stored = await observer.Messages.AsNoTracking().SingleAsync(m => m.ConversationId == completed.ConversationId, ct);
        stored.CitationsJson.ShouldBe("[]");
        if (answerFirst) stored.Answer.ShouldBeEmpty();
        else stored.Answer.ShouldNotContain("7 years");
    }

    private sealed class BeforeCommit : SaveChangesInterceptor
    {
        internal TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult(true);
            await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken).ConfigureAwait(false);
            return result;
        }
    }

    [Fact]
    public async Task Revocation_while_model_runs_prevents_answer_delivery()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid collection;
        await using (var seed = database.Create("tenant-a")) collection = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention is 7 years.", reader: reader);
        await using var db = database.Create("tenant-a");
        var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            await using var admin = database.Create("tenant-a");
            await KnowledgeTestDatabase.Collections(admin, owner).UpdateAsync(collection, new("Policies", Revision: 1), CancellationToken.None);
            return ModelResponse("Records retention is 7 years. [1]");
        });
        var response = await Create(db, reader, model).AskAsync(new("records retention", collection), CancellationToken.None);
        response.Refused.ShouldBeTrue();
        response.Reason.ShouldBe("access_changed");
        response.Citations.ShouldBeEmpty();
        response.Answer.ShouldNotContain("7");
    }

    [Fact]
    public async Task History_hides_answer_and_quotes_after_source_access_is_revoked()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid collection;
        await using (var seed = database.Create("tenant-a")) collection = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention is 7 years.", reader: reader);
        await using var db = database.Create("tenant-a");
        var assistant = Create(db, reader, ReturningModel("Records retention is 7 years. [1]"));
        var answer = await assistant.AskAsync(new("records retention", collection), CancellationToken.None);
        await using (var admin = database.Create("tenant-a"))
            await KnowledgeTestDatabase.Collections(admin, owner).UpdateAsync(collection, new("Policies", Revision: 1), CancellationToken.None);
        var history = await assistant.ReadConversationAsync(answer.ConversationId, CancellationToken.None);
        history.Messages.Single().AccessRevoked.ShouldBeTrue();
        history.Messages.Single().Answer.ShouldBeEmpty();
        history.Messages.Single().Citations.ShouldBeEmpty();
        await Should.ThrowAsync<NotFoundException>(() => Create(db, owner, ReturningModel("Ignored [1]"))
            .ReadConversationAsync(answer.ConversationId, CancellationToken.None));
    }

    [Theory]
    [InlineData("private")]
    [InlineData("tenant")]
    public async Task Access_reduction_erases_only_newly_denied_dependent_copies_across_regrant(string visibility)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid retained = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;
        await using var db = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "Records retention is 7 years.",
            visibility, visibility == "private" ? reader : null);
        Guid independent = await KnowledgeTestDatabase.SeedAsync(db, owner, "Records retention is 11 years.", reader: reader);
        var collections = KnowledgeTestDatabase.Collections(db, owner);
        await collections.UpdateAsync(collection, new("Policies", Visibility: visibility,
            AllowedUserIds: visibility == "private" ? [reader, retained] : [retained], Revision: 1), ct);

        const string answer = "Records retention is 7 years. [1]";
        using var model = ReturningModel(answer);
        var assistant = Create(db, reader, model);
        var affected = await assistant.AskAsync(new("records retention", collection), ct);
        var ownerTurn = await Create(db, owner, model).AskAsync(new("records retention", collection), ct);
        var memberTurn = await Create(db, retained, model).AskAsync(new("records retention", collection), ct);
        using var otherModel = ReturningModel("Records retention is 11 years. [1]");
        var unrelated = await Create(db, reader, otherModel).AskAsync(new("records retention", independent), ct);

        await collections.UpdateAsync(collection, new("Policies", AllowedUserIds: [retained], Revision: 2), ct);
        await using var persisted = database.Create("tenant-a");
        var erased = await persisted.Messages.AsNoTracking().SingleAsync(m => m.ConversationId == affected.ConversationId, ct);
        erased.Answer.ShouldBeEmpty();
        erased.CitationsJson.ShouldBe("[]");
        erased.EvidenceDependenciesJson.ShouldContain(affected.Citations.Single().DocumentId.ToString());

        await collections.UpdateAsync(collection, new("Policies", AllowedUserIds: [reader, retained], Revision: 3), ct);
        var history = await assistant.ReadConversationAsync(affected.ConversationId, ct);
        history.Messages.Single().AccessRevoked.ShouldBeTrue();
        history.Messages.Single().Answer.ShouldBeEmpty();
        history.Messages.Single().Citations.ShouldBeEmpty();
        (await Create(db, owner, model).ReadConversationAsync(ownerTurn.ConversationId, ct)).Messages.Single().Answer.ShouldBe(answer);
        (await Create(db, retained, model).ReadConversationAsync(memberTurn.ConversationId, ct)).Messages.Single().Answer.ShouldBe(answer);
        (await assistant.ReadConversationAsync(unrelated.ConversationId, ct)).Messages.Single().Answer.ShouldBe("Records retention is 11 years. [1]");
    }

    [Fact]
    public async Task History_revalidates_all_model_evidence_even_when_the_model_omits_a_citation()
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        await using (var seed = database.Create("tenant-a"))
        {
            await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention is 7 years.", reader: reader);
            await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention exceptions are listed separately.", reader: reader);
        }
        await using var db = database.Create("tenant-a");
        var assistant = Create(db, reader, ReturningModel("Records retention policy is documented. [1]"));
        var answer = await assistant.AskAsync(new("records retention"), CancellationToken.None);
        answer.Refused.ShouldBeFalse();
        Guid citedDocument = answer.Citations.Single().DocumentId;
        Guid uncitedCollection = await db.Documents.Where(d => d.Id != citedDocument).Select(d => d.CollectionId).SingleAsync();
        await using (var admin = database.Create("tenant-a"))
            await KnowledgeTestDatabase.Collections(admin, owner).UpdateAsync(uncitedCollection, new("Policies", Revision: 1), CancellationToken.None);

        var history = await assistant.ReadConversationAsync(answer.ConversationId, CancellationToken.None);
        history.Messages.Single().AccessRevoked.ShouldBeTrue();
        history.Messages.Single().Answer.ShouldBeEmpty();
        history.Messages.Single().Citations.ShouldBeEmpty();
        var erased = await db.Messages.AsNoTracking().SingleAsync(m => m.ConversationId == answer.ConversationId);
        erased.Answer.ShouldBeEmpty();
        erased.CitationsJson.ShouldBe("[]");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stale_expected_version_preserves_document_chunks_and_copied_history(bool upload)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        await using var current = database.Create("tenant-a");
        Guid collection = await KnowledgeTestDatabase.SeedAsync(current, owner, "Records retention is 7 years.");
        Guid documentId = await current.Documents.Select(d => d.Id).SingleAsync();

        // A caller has version 1 tracked while another request publishes version 2.
        await using var stale = database.Create("tenant-a");
        (await stale.Documents.SingleAsync(document => document.Id == documentId)).Version.ShouldBe(1);
        await KnowledgeTestDatabase.Documents(current, owner).AddTextAsync(collection,
            new("Current policy", "Records retention is 10 years.", documentId), CancellationToken.None);
        var assistant = Create(current, owner, ReturningModel("Records retention is 10 years. [1]"));
        var answer = await assistant.AskAsync(new("records retention", collection), CancellationToken.None);
        answer.Refused.ShouldBeFalse();
        string documentBefore = JsonSerializer.Serialize(await current.Documents.AsNoTracking().SingleAsync());
        string chunksBefore = JsonSerializer.Serialize(await current.Chunks.AsNoTracking().OrderBy(c => c.Ordinal).ToArrayAsync());
        string historyBefore = JsonSerializer.Serialize(await current.Messages.AsNoTracking().SingleAsync());

        var documents = KnowledgeTestDatabase.Documents(stale, owner);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("Stale replacement must never be published."));
        var failure = await Should.ThrowAsync<CustomException>(() => upload
            ? documents.UploadAsync(collection, input, "replacement.txt", "Stale policy", documentId, 1, CancellationToken.None)
            : documents.AddTextAsync(collection, new("Stale policy", "Stale replacement must never be published.", documentId, 1), CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        stale.ChangeTracker.HasChanges().ShouldBeFalse();
        // Even a caller saving after catching the conflict must have no staged erasure to commit.
        (await stale.SaveChangesAsync()).ShouldBe(0);

        await using var verification = database.Create("tenant-a");
        JsonSerializer.Serialize(await verification.Documents.AsNoTracking().SingleAsync()).ShouldBe(documentBefore);
        JsonSerializer.Serialize(await verification.Chunks.AsNoTracking().OrderBy(c => c.Ordinal).ToArrayAsync()).ShouldBe(chunksBefore);
        JsonSerializer.Serialize(await verification.Messages.AsNoTracking().SingleAsync()).ShouldBe(historyBefore);
        var history = await assistant.ReadConversationAsync(answer.ConversationId, CancellationToken.None);
        history.Messages.Single().AccessRevoked.ShouldBeFalse();
        history.Messages.Single().Answer.ShouldBe("Records retention is 10 years. [1]");
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("delete-document")]
    [InlineData("delete-collection")]
    public async Task Source_mutation_physically_purges_copied_history_and_preserves_independent_turns(string mutation)
    {
        using var database = new KnowledgeTestDatabase();
        Guid owner = Guid.NewGuid();
        Guid reader = Guid.NewGuid();
        Guid affected;
        Guid independent;
        await using (var seed = database.Create("tenant-a"))
        {
            affected = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention is 7 years. Confidential directive ALPHA-7.", reader: reader);
            independent = await KnowledgeTestDatabase.SeedAsync(seed, owner, "Records retention is 11 years.", reader: reader);
        }
        await using var db = database.Create("tenant-a");
        var assistant = Create(db, reader, ReturningModel("Records retention is 7 years. [1]"));
        var affectedAnswer = await assistant.AskAsync(new("records retention", affected), CancellationToken.None);
        var independentAnswer = await Create(db, reader, ReturningModel("Records retention is 11 years. [1]"))
            .AskAsync(new("records retention", independent), CancellationToken.None);
        Guid affectedDocument = affectedAnswer.Citations.Single().DocumentId;

        await using (var admin = database.Create("tenant-a"))
        {
            if (mutation == "replace")
                await KnowledgeTestDatabase.Documents(admin, owner).AddTextAsync(affected,
                    new("Updated policy", "Records retention is 20 years.", affectedDocument), CancellationToken.None);
            else if (mutation == "delete-document")
                await KnowledgeTestDatabase.Documents(admin, owner).DeleteAsync(affectedDocument, CancellationToken.None);
            else
                await KnowledgeTestDatabase.Collections(admin, owner).DeleteAsync(affected, CancellationToken.None);
        }

        await using (var persisted = database.Create("tenant-a"))
        {
            var purged = await persisted.Messages.SingleAsync(m => m.ConversationId == affectedAnswer.ConversationId);
            purged.Answer.ShouldBeEmpty();
            purged.CitationsJson.ShouldBe("[]");
            purged.EvidenceDependenciesJson.ShouldContain(affectedDocument.ToString());
            purged.EvidenceDependenciesJson.ShouldNotContain("ALPHA-7");
            var retained = await persisted.Messages.SingleAsync(m => m.ConversationId == independentAnswer.ConversationId);
            retained.Answer.ShouldBe("Records retention is 11 years. [1]");
            retained.CitationsJson.ShouldContain("11 years");
        }
        var history = await assistant.ReadConversationAsync(affectedAnswer.ConversationId, CancellationToken.None);
        history.Messages.Single().AccessRevoked.ShouldBeTrue();
        history.Messages.Single().Answer.ShouldBeEmpty();
        history.Messages.Single().Citations.ShouldBeEmpty();
        var independentHistory = await assistant.ReadConversationAsync(independentAnswer.ConversationId, CancellationToken.None);
        independentHistory.Messages.Single().AccessRevoked.ShouldBeFalse();
    }

    [Theory]
    [InlineData("A claim without citation", 1)]
    [InlineData("An invented source [99]", 99)]
    [InlineData("An external link https://example.invalid [1]", 1)]
    [InlineData("<script>anything</script> [1]", 1)]
    public void Invalid_model_citations_are_rejected(string answer, int citation)
    {
        string json = JsonSerializer.Serialize(new { answer, citationNumbers = new[] { citation }, evidenceStatus = "supported" });
        var evidence = new CitationDto(1, Guid.NewGuid(), 1, "Policy", "policy.txt", Guid.NewGuid(), null, "Paragraph 1", "A source", 1, "/source");
        KnowledgeAssistant.ParseResponse(json, [evidence]).ShouldBeNull();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"insufficientEvidence":false}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"insufficientEvidence":true}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"unknown"}""")]
    [InlineData("""{"citationNumbers":[1],"evidenceStatus":"supported"}""")]
    [InlineData("""{"answer":"Supported [1]","evidenceStatus":"supported"}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":null}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"supported","insufficientEvidence":false}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"insufficient","evidenceStatus":"supported"}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":["1"],"evidenceStatus":"supported"}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":null,"evidenceStatus":"supported"}""")]
    [InlineData("""{"answer":null,"citationNumbers":[1],"evidenceStatus":"supported"}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"Supported"}""")]
    [InlineData("""{"answer":"Supported [1]","citationNumbers":[1],"EvidenceStatus":"supported"}""")]
    public void Invalid_or_legacy_model_contracts_are_rejected(string payload)
    {
        var evidence = new CitationDto(1, Guid.NewGuid(), 1, "Policy", "policy.txt", Guid.NewGuid(), null, "Paragraph 1", "A source", 1, "/source");
        KnowledgeAssistant.ParseResponse(payload, [evidence]).ShouldBeNull();
    }

    private static KnowledgeAssistant Create(KnowledgeDbContext db, Guid user, IChatClient model)
    {
        var access = new KnowledgeAccess(db, KnowledgeTestDatabase.Caller("tenant-a", user));
        return new(db, access, new LexicalKnowledgeRetriever(db, access), model, Options.Create(new KnowledgeOptions()), TimeProvider.System);
    }

    private static IChatClient ReturningModel(string answer)
    {
        var model = Substitute.For<IChatClient>();
        model.GetResponseAsync(Arg.Any<IEnumerable<ChatMessage>>(), Arg.Any<ChatOptions?>(), Arg.Any<CancellationToken>()).Returns(ModelResponse(answer));
        return model;
    }

    private static ChatResponse ModelResponse(string answer) => new(new ChatMessage(ChatRole.Assistant,
        JsonSerializer.Serialize(new { answer, citationNumbers = new[] { 1 }, evidenceStatus = "supported" })));
}

