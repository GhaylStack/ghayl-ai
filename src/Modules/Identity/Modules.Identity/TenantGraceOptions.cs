using System;

namespace GhaylAI.Modules.Identity;

file static class TenantValidityDefaults
{
    internal static readonly TimeSpan GracePeriod = TimeSpan.FromDays(7);
}

public sealed class TenantGraceOptions
{
    public const string SectionName = "Billing";

    public TenantGraceOptions()
    {
        GracePeriodDays = TenantValidityDefaults.GracePeriod.Days;
    }

    public int GracePeriodDays { get; set; }
}
