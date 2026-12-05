namespace GhaylAI.Modules.Organizations.Contracts;

public sealed record ScopedOrganizationUnit(Guid Id, string Name, string? ArabicName);

public interface IOrganizationParticipants
{
    Task<IReadOnlyList<ScopedOrganizationUnit>> ListActiveUnitsAsync(string permission, CancellationToken cancellationToken = default);
    Task<bool> HasScopeAsync(Guid subject, Guid unitId, string permission, CancellationToken cancellationToken = default);
    Task<bool> IsActiveMemberAsync(Guid subject, Guid unitId, CancellationToken cancellationToken = default);
    Task<bool> IsActiveUnitAsync(Guid unitId, CancellationToken cancellationToken = default);
}
