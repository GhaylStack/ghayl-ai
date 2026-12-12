using Microsoft.AspNetCore.Identity;

namespace GhaylAI.Modules.Identity.Domain;

[GhaylAI.Framework.Core.StoredName("FshRoleClaim")]
public class GhaylRoleClaim : IdentityRoleClaim<string>
{
    public string? CreatedBy { get; init; }
    public DateTimeOffset CreatedOn { get; init; }
}