using GhaylAI.Framework.Core.Domain;

namespace GhaylAI.Modules.Billing;

/// <summary>Deployment default for new seed plans and previously unbound wallets. Never changes existing money.</summary>
public sealed class BillingCurrencyOptions
{
    public const string SectionName = "Billing";

    public string DefaultCurrency { get; set; } = Money.DefaultCurrency;

    internal static bool IsCurrencyCode(string? currency) =>
        currency is { Length: 3 } && currency.All(char.IsAsciiLetterUpper);
}
