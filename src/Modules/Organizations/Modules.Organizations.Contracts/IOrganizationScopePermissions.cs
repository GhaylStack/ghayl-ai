namespace GhaylAI.Modules.Organizations.Contracts;

/// <summary>A module can opt its own registered tenant permissions into organizational scope via DI.</summary>
public interface IOrganizationScopePermissions
{
    IReadOnlyCollection<string> Permissions { get; }
}
