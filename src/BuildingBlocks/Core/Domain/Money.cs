namespace GhaylAI.Framework.Core.Domain;

public sealed record Money
{
    public const string DefaultCurrency = "OMR";
    public decimal Amount { get; init; }
    public string Currency { get; init; }

    public Money(decimal amount, string currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        Amount = amount;
        Currency = currency.ToUpperInvariant();
    }

    public static Money Zero(string currency = DefaultCurrency) => new(0m, currency);

    /// <summary>OMR uses three decimal places; preserve the existing two-place policy for other currencies.</summary>
    public static int FractionDigits(string currency) =>
        string.Equals(currency, "OMR", StringComparison.OrdinalIgnoreCase) ? 3 : 2;

    public Money Add(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        EnsureSameCurrency(other);
        return this with { Amount = Amount + other.Amount };
    }

    public Money Subtract(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        EnsureSameCurrency(other);
        return this with { Amount = Amount - other.Amount };
    }

    public Money Multiply(decimal factor) => this with { Amount = Amount * factor };

    public Money Round(int decimals) =>
        this with { Amount = Math.Round(Amount, decimals, MidpointRounding.AwayFromZero) };

    public static Money operator +(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        return left.Add(right);
    }

    public static Money operator -(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(left);
        return left.Subtract(right);
    }

    public static Money operator *(Money left, decimal right)
    {
        ArgumentNullException.ThrowIfNull(left);
        return left.Multiply(right);
    }

    private void EnsureSameCurrency(Money other)
    {
        if (!string.Equals(Currency, other.Currency, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Cannot operate on Money with different currencies: {Currency} and {other.Currency}.");
        }
    }
}
