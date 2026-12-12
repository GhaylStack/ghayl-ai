using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Knowledge;

internal static class KnowledgeSourceReviewEndpoints
{
    internal static void Map(RouteGroupBuilder knowledge)
    {
        var group = knowledge.MapGroup("/documents/{id:guid}/versions/{documentVersion:int}/review")
            .RequirePermission(KnowledgePermissions.Read);
        group.MapGet("/", async (Guid id, int documentVersion, KnowledgeSourceReviews reviews, CancellationToken ct) =>
            Results.Ok(await reviews.ReadAsync(id, documentVersion, ct).ConfigureAwait(false)))
            .WithName("GetKnowledgeSourceReview");
        group.MapPost("/submit", async (Guid id, int documentVersion, KnowledgeSourceReviews reviews, CancellationToken ct) =>
            Results.Ok(await reviews.ChangeAsync(id, documentVersion, SourceReviewAction.Submit, ct).ConfigureAwait(false)))
            .WithName("SubmitKnowledgeSourceReview").RequirePermission(KnowledgePermissions.Manage);
        group.MapPost("/withdraw", async (Guid id, int documentVersion, KnowledgeSourceReviews reviews, CancellationToken ct) =>
            Results.Ok(await reviews.ChangeAsync(id, documentVersion, SourceReviewAction.Withdraw, ct).ConfigureAwait(false)))
            .WithName("WithdrawKnowledgeSourceReview").RequirePermission(KnowledgePermissions.Manage);
        group.MapPost("/decision", async (Guid id, int documentVersion, SourceDecision request, KnowledgeSourceReviews reviews, CancellationToken ct) =>
        {
            var action = request.Decision switch
            {
                "approve" => SourceReviewAction.Approve,
                "reject" => SourceReviewAction.Reject,
                "revoke" => SourceReviewAction.Revoke,
                _ => throw KnowledgeValidation.Invalid("Choose approve, reject or revoke."),
            };
            return Results.Ok(await reviews.ChangeAsync(id, documentVersion, action, ct).ConfigureAwait(false));
        }).WithName("DecideKnowledgeSourceReview").RequirePermission(KnowledgePermissions.ReviewSource);
    }

    internal sealed record SourceDecision(string Decision);
}
