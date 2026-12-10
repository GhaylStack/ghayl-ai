using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GhaylAI.Modules.Knowledge;

internal static class KnowledgeIndexEndpoints
{
    internal static void Map(RouteGroupBuilder knowledge)
    {
        var group = knowledge.MapGroup("/index");
        group.RequireAuthorization(policy => policy.RequireRole(RoleConstants.Admin));
        group.RequirePermission(KnowledgePermissions.ManageIndex);
        group.MapGet("/", async (KnowledgeIndexOperations index, CancellationToken ct) =>
            Results.Ok(await index.StatusAsync(ct).ConfigureAwait(false))).WithName("GetKnowledgeIndex");
        group.MapPost("/generations", async (BeginIndexRequest request, KnowledgeIndexOperations index, CancellationToken ct) =>
            Results.Ok(new { Id = await index.BeginAsync(request.Profile, ct).ConfigureAwait(false) }))
            .WithName("StageKnowledgeIndex");
        group.MapPost("/generations/{id:guid}/advance", async (Guid id, KnowledgeIndexOperations index, CancellationToken ct) =>
            Results.Ok(new { IndexedChunks = await index.AdvanceAsync(id, ct).ConfigureAwait(false) }))
            .WithName("AdvanceKnowledgeIndex");
        group.MapPost("/generations/{id:guid}/activate", async (Guid id, SwitchIndexRequest request, KnowledgeIndexOperations index, CancellationToken ct) =>
        {
            await index.SwitchAsync(id, request.ExpectedActiveGenerationId, false, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithName("ActivateKnowledgeIndex");
        group.MapPost("/generations/{id:guid}/rollback", async (Guid id, SwitchIndexRequest request, KnowledgeIndexOperations index, CancellationToken ct) =>
        {
            await index.SwitchAsync(id, request.ExpectedActiveGenerationId, true, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithName("RollbackKnowledgeIndex");
        group.MapDelete("/generations/{id:guid}", async (Guid id, KnowledgeIndexOperations index, CancellationToken ct) =>
        {
            await index.DeleteInactiveAsync(id, ct).ConfigureAwait(false);
            return Results.NoContent();
        }).WithName("DeleteInactiveKnowledgeIndex");
    }

    internal sealed record BeginIndexRequest(string Profile);
    internal sealed record SwitchIndexRequest(Guid? ExpectedActiveGenerationId);
}