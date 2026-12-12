using Mediator;

namespace GhaylAI.Modules.Organizations.Contracts.v1;

public sealed record OrganizationCapabilities(bool ManageHierarchy, bool ManageMembers, bool ManageGrants, bool ManageRoots);
public sealed record GetOrganizationCapabilitiesQuery(Guid? UnitId) : IQuery<OrganizationCapabilities>;
