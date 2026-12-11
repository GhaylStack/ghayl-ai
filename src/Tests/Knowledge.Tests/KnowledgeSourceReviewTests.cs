using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Contracts;
using GhaylAI.Modules.Knowledge.Data;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using System.Security.Claims;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class KnowledgeSourceReviewTests
{
    private static KnowledgeSourceReviews Reviews(KnowledgeDbContext db, Guid actor, params Claim[] claims)
    {
        var caller = KnowledgeTestDatabase.Caller(db.TenantInfo!.Id, actor);
        caller.GetUserClaims().Returns(claims);
        return new(db, new KnowledgeAccess(db, caller), TimeProvider.System);
    }

    [Theory]
    [InlineData(ClaimConstants.ActorSubject)]
    [InlineData(ClaimConstants.ActorTenant)]
    public async Task Impersonation_cannot_supply_either_side_of_a_review(string marker)
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        Guid maker = Guid.NewGuid(), checker = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, maker, "Restricted review.", reader: checker);
        Guid id = await db.Documents.Select(d => d.Id).SingleAsync();
        var ct = CancellationToken.None;
        var proxyOwner = Reviews(db, maker, new Claim(marker, "operator"));
        var proxyChecker = Reviews(db, checker, new Claim(marker, "operator"));
        (await proxyOwner.ReadAsync(id, 1, ct)).IsDirectActor.ShouldBeFalse();
        await Should.ThrowAsync<ForbiddenException>(() => proxyOwner.ChangeAsync(id, 1, SourceReviewAction.Submit, ct));
        (await db.SourceReviews.AnyAsync()).ShouldBeFalse();
        await Reviews(db, maker).ChangeAsync(id, 1, SourceReviewAction.Submit, ct);
        foreach (var action in new[] { SourceReviewAction.Approve, SourceReviewAction.Reject, SourceReviewAction.Revoke })
            await Should.ThrowAsync<ForbiddenException>(() => proxyChecker.ChangeAsync(id, 1, action, ct));
        await Should.ThrowAsync<ForbiddenException>(() => proxyOwner.ChangeAsync(id, 1, SourceReviewAction.Withdraw, ct));
        (await Reviews(db, checker).ReadAsync(id, 1, ct)).Status.ShouldBe("pending");
    }

    [Fact]
    public async Task Review_routes_require_both_current_read_permission_and_the_correct_write_permission()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Services.AddApiVersioning();
        builder.Services.AddAuthorization();
        var module = new KnowledgeModule();
        module.ConfigureServices(builder);
        await using var app = builder.Build();
        module.MapEndpoints(app);
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints)
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName.EndsWith("KnowledgeSourceReview", StringComparison.Ordinal) == true)
            .ToDictionary(
            e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName,
            e => e.Metadata.GetOrderedMetadata<IRequiredPermissionMetadata>().SelectMany(m => m.RequiredPermissions).ToHashSet());
        endpoints["GetKnowledgeSourceReview"].SetEquals([KnowledgePermissions.Read]).ShouldBeTrue();
        endpoints["SubmitKnowledgeSourceReview"].SetEquals([KnowledgePermissions.Read, KnowledgePermissions.Manage]).ShouldBeTrue();
        endpoints["WithdrawKnowledgeSourceReview"].SetEquals([KnowledgePermissions.Read, KnowledgePermissions.Manage]).ShouldBeTrue();
        endpoints["DecideKnowledgeSourceReview"].SetEquals([KnowledgePermissions.Read, KnowledgePermissions.ReviewSource]).ShouldBeTrue();
    }

    [Fact]
    public async Task Approval_binds_an_independent_decision_to_one_revision_and_retries_are_idempotent()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        Guid owner = Guid.NewGuid(), checker = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "The office opens at nine.", reader: checker);
        var doc = await db.Documents.SingleAsync();
        var maker = Reviews(db, owner);
        var reviewer = Reviews(db, checker);
        var ct = CancellationToken.None;
        (await reviewer.ReadAsync(doc.Id, 1, ct)).Status.ShouldBe("unsubmitted");
        (await maker.ChangeAsync(doc.Id, 1, SourceReviewAction.Submit, ct)).Status.ShouldBe("pending");
        await Should.ThrowAsync<ForbiddenException>(() => maker.ChangeAsync(doc.Id, 1, SourceReviewAction.Approve, ct));
        for (int attempt = 0; attempt < 2; attempt++)
            (await reviewer.ChangeAsync(doc.Id, 1, SourceReviewAction.Approve, ct)).Status.ShouldBe("approved");
        var receipt = await db.SourceReviews.AsNoTracking().SingleAsync();
        receipt.SubmittedBy.ShouldBe(owner);
        receipt.DecidedBy.ShouldBe(checker);
        receipt.ContentHash.ShouldBe(doc.ContentHash);
        await Should.ThrowAsync<CustomException>(() => reviewer.ChangeAsync(doc.Id, 1, SourceReviewAction.Reject, ct));
        await KnowledgeTestDatabase.Documents(db, owner)
            .AddTextAsync(collection, new TextDocumentRequest("Opening time", "The office opens at ten.", doc.Id, 1), ct);
        await Should.ThrowAsync<CustomException>(() => reviewer.ChangeAsync(doc.Id, 1, SourceReviewAction.Approve, ct));
        (await reviewer.ReadAsync(doc.Id, 2, ct)).Status.ShouldBe("unsubmitted");
        await KnowledgeTestDatabase.Documents(db, owner).DeleteAsync(doc.Id, ct);
        (await db.SourceReviews.AsNoTracking().AnyAsync()).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_withdrawn_approval_retains_the_decision_metadata_until_the_source_is_deleted(bool byOwner)
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        Guid owner = Guid.NewGuid(), checker = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "A versioned source.", reader: checker);
        Guid id = await db.Documents.Select(d => d.Id).SingleAsync();
        var maker = Reviews(db, owner);
        var reviewer = Reviews(db, checker);
        var ct = CancellationToken.None;
        await maker.ChangeAsync(id, 1, SourceReviewAction.Submit, ct);
        await reviewer.ChangeAsync(id, 1, SourceReviewAction.Approve, ct);
        await (byOwner ? maker.ChangeAsync(id, 1, SourceReviewAction.Withdraw, ct) : reviewer.ChangeAsync(id, 1, SourceReviewAction.Revoke, ct));
        (await reviewer.ReadAsync(id, 1, ct)).Status.ShouldBe("withdrawn");
        await Should.ThrowAsync<CustomException>(() => reviewer.ChangeAsync(id, 1, SourceReviewAction.Approve, ct));
        var receipt = await db.SourceReviews.AsNoTracking().SingleAsync();
        receipt.Decision.ShouldBe("approved");
        receipt.WithdrawnBy.ShouldBe(byOwner ? owner : checker);
    }

    [Fact]
    public async Task A_rejection_is_final_for_the_submitted_version()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        Guid owner = Guid.NewGuid(), checker = Guid.NewGuid();
        await KnowledgeTestDatabase.SeedAsync(db, owner, "A draft source.", "tenant");
        Guid id = await db.Documents.Select(d => d.Id).SingleAsync();
        var maker = Reviews(db, owner);
        var reviewer = Reviews(db, checker);
        var ct = CancellationToken.None;
        await maker.ChangeAsync(id, 1, SourceReviewAction.Submit, ct);
        (await reviewer.ChangeAsync(id, 1, SourceReviewAction.Reject, ct)).Status.ShouldBe("rejected");
        await Should.ThrowAsync<CustomException>(() => reviewer.ChangeAsync(id, 1, SourceReviewAction.Approve, ct));
        await Should.ThrowAsync<CustomException>(() => maker.ChangeAsync(id, 1, SourceReviewAction.Withdraw, ct));
    }

    [Fact]
    public async Task A_checker_requires_current_source_access_even_when_the_source_is_pending()
    {
        using var database = new KnowledgeTestDatabase();
        await using var db = database.Create("tenant-a");
        Guid owner = Guid.NewGuid(), checker = Guid.NewGuid();
        Guid collection = await KnowledgeTestDatabase.SeedAsync(db, owner, "A restricted source.", reader: checker);
        Guid id = await db.Documents.Select(d => d.Id).SingleAsync();
        var ct = CancellationToken.None;
        await Reviews(db, owner).ChangeAsync(id, 1, SourceReviewAction.Submit, ct);
        await Should.ThrowAsync<ForbiddenException>(() => Reviews(db, checker).ChangeAsync(id, 1, SourceReviewAction.Submit, ct));
        await KnowledgeTestDatabase.Collections(db, owner).UpdateAsync(collection, new("Policies", Visibility: "private", Revision: 1), ct);
        await Should.ThrowAsync<NotFoundException>(() => Reviews(db, checker).ChangeAsync(id, 1, SourceReviewAction.Approve, ct));
        await using var foreign = database.Create("tenant-b");
        await Should.ThrowAsync<NotFoundException>(() => Reviews(foreign, owner).ReadAsync(id, 1, ct));
    }
}
