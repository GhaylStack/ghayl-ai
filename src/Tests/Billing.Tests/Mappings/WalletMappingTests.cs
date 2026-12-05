using GhaylAI.Framework.Core.Domain;
using GhaylAI.Modules.Billing.Domain;
using GhaylAI.Modules.Billing.Mappings;
using GhaylAI.Modules.Billing.Contracts;
using Shouldly;
using Xunit;

namespace Billing.Tests.Mappings;

public sealed class WalletMappingTests
{
    [Fact]
    public void Wallet_ToDto_emits_string_status_and_balance()
    {
        var w = Wallet.Create("tenant-a", "USD");
        w.Credit(new Money(50m, "USD"), WalletTransactionKind.Topup, "Top-up", "req-1");
        var dto = w.ToDto();
        dto.Balance.ShouldBe(50m);
        dto.SupportsCurrencyAwareTopups.ShouldBeTrue();
        dto.Status.ShouldBe("Active");
        dto.RecentTransactions.Count.ShouldBe(1);
        dto.RecentTransactions[0].Kind.ShouldBe("Topup");
    }

    [Fact]
    public void TopupRequest_ToDto_emits_string_status()
    {
        var r = TopupRequest.Create("tenant-a", 25m, "USD", "note", "u1");
        r.ToDto().Status.ShouldBe("Pending");
    }
}
