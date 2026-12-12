namespace GhaylAI.Modules.Organizations.Contracts;

/// <summary>Checks a named subject in an already resolved tenant, including a background job scope.</summary>
public interface IOrganizationDuty
{
    Task<bool> IsEligibleAsync(string tenantId, Guid userId, Guid unitId, string permission, CancellationToken cancellationToken = default);
}
