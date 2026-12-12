using GhaylAI.Framework.Core.Localization;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Contracts.DTOs;
using GhaylAI.Modules.Identity.Contracts.v1.Tokens.TokenGeneration;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using System.ComponentModel;

namespace GhaylAI.Modules.Identity.Features.v1.Tokens.TokenGeneration;

public static class GenerateTokenEndpoint
{
    /// <summary>
    /// Keep the original public constant for clients that still target older servers.
    /// Both names are optional shell hints. Neither grants permissions or selects a tenant.
    /// </summary>
    public const string AppHeader = "X-FSH-App";
    public const string GhaylAppHeader = "X-Ghayl-App";
    public const string AppAdmin = "admin";
    public const string AppDashboard = "dashboard";

    public static RouteHandlerBuilder MapGenerateTokenEndpoint(this IEndpointRouteBuilder endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        return endpoint.MapPost("/token/issue",
            [AllowAnonymous] async Task<Results<Ok<TokenResponse>, UnauthorizedHttpResult, ProblemHttpResult>>
            ([FromBody] GenerateTokenCommand command,
            [DefaultValue("root")][FromHeader] string tenant,
            [FromHeader(Name = GhaylAppHeader)] string? app,
            [FromHeader(Name = AppHeader)] string? legacyApp,
            [FromServices] IMediator mediator,
            [FromServices] IStringLocalizer<SharedResources> localizer,
            CancellationToken ct) =>
            {
                // Treat contradictory old/new client hints as invalid before issuing credentials.
                if (HasAmbiguousApp(app, legacyApp))
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status400BadRequest,
                        title: localizer["Error.BadRequest"]);
                }

                if (IsRootViaDashboard(tenant, string.IsNullOrWhiteSpace(app) ? legacyApp : app))
                {
                    return TypedResults.Problem(
                        statusCode: StatusCodes.Status403Forbidden,
                        title: localizer["Error.AppBoundary"],
                        detail: localizer["Error.AppBoundary.Detail"]);
                }

                var token = await mediator.Send(command, ct);
                return token is null
                    ? TypedResults.Unauthorized()
                    : TypedResults.Ok(token);
            })
            .WithName("IssueJwtTokens")
            .WithSummary("Issue JWT access and refresh tokens")
            .WithDescription("Submit credentials and the tenant header. Use X-Ghayl-App for the optional app hint (admin or dashboard). Conflicting client hints return 400. Dashboard requests for root return 403.")
            .Produces<TokenResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status500InternalServerError);
    }

    internal static bool HasAmbiguousApp(string? modern, string? legacy)
    {
        // ASP.NET joins repeated header fields with commas when binding a string.
        if (modern?.Contains(',', StringComparison.Ordinal) == true || legacy?.Contains(',', StringComparison.Ordinal) == true)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(modern)
            && !string.IsNullOrWhiteSpace(legacy)
            && !string.Equals(modern.Trim(), legacy.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsRootViaDashboard(string tenant, string? app)
    {
        return string.Equals(tenant.Trim(), MultitenancyConstants.Root.Id, StringComparison.OrdinalIgnoreCase)
            && string.Equals(app?.Trim(), AppDashboard, StringComparison.OrdinalIgnoreCase);
    }
}
