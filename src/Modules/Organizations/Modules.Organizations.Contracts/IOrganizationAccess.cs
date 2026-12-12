namespace GhaylAI.Modules.Organizations.Contracts;

/// <summary>Checks the current caller's native permission and live scope in the resolved tenant.</summary>
public interface IOrganizationAccess
{
    Task<bool> CanAccessAsync(Guid unitId, string permission, CancellationToken cancellationToken = default);
}
