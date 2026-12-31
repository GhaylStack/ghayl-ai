using System;

namespace GhaylAI.Modules.Identity.Data;

file static class PasswordPolicyDefaults
{
    internal const int HistoryDepth = 5;
    internal const bool EnforceExpiry = true;
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);
    internal static readonly TimeSpan WarningWindow = TimeSpan.FromDays(14);
}

public class PasswordPolicyOptions
{
    public PasswordPolicyOptions()
    {
        PasswordHistoryCount = PasswordPolicyDefaults.HistoryDepth;
        EnforcePasswordExpiry = PasswordPolicyDefaults.EnforceExpiry;
        PasswordExpiryDays = PasswordPolicyDefaults.Lifetime.Days;
        PasswordExpiryWarningDays = PasswordPolicyDefaults.WarningWindow.Days;
    }

    public int PasswordHistoryCount { get; set; }

    public int PasswordExpiryDays { get; set; }

    public int PasswordExpiryWarningDays { get; set; }

    public bool EnforcePasswordExpiry { get; set; }
}
