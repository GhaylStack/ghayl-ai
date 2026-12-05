using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using Mediator;

namespace GhaylAI.Modules.Multitenancy.Contracts.v1.UpdateTenantTheme;

public sealed record UpdateTenantThemeCommand(TenantThemeDto Theme) : ICommand;