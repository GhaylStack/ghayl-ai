namespace GhaylAI.Modules.Multitenancy;

public sealed class TenantBillingOptions
{
    public const string SectionName = "Billing";

    // The binder can supply either window independently, including an explicit zero.
    private int? _configuredGrace;
    private int? _configuredNotice;

    public string DefaultPlanKey { get; set; } = "free";

    public int GracePeriodDays
    {
        get => _configuredGrace ?? 7;
        set => _configuredGrace = value;
    }

    public int ExpiryNotificationLeadDays
    {
        get => _configuredNotice ?? 7;
        set => _configuredNotice = value;
    }
}
