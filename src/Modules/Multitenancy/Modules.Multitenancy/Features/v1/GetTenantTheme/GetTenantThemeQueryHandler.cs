using GhaylAI.Modules.Multitenancy.Contracts;
using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using GhaylAI.Modules.Multitenancy.Contracts.v1.GetTenantTheme;
using Mediator;

namespace GhaylAI.Modules.Multitenancy.Features.v1.GetTenantTheme;

public sealed class GetTenantThemeQueryHandler(ITenantThemeService themeService)
    : IQueryHandler<GetTenantThemeQuery, TenantThemeDto>
{
    public async ValueTask<TenantThemeDto> Handle(GetTenantThemeQuery query, CancellationToken cancellationToken)
    {
        return await themeService.GetCurrentTenantThemeAsync(cancellationToken);
    }
}