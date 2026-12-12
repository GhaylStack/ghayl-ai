using GhaylAI.Modules.Billing.Features.v1.Wallets.CreateTopupRequest;
using GhaylAI.Modules.Billing.Contracts.v1.Wallets;
using Shouldly;
using Xunit;

namespace Billing.Tests.Validators;

public sealed class CreateTopupRequestValidatorTests
{
    private readonly CreateTopupRequestCommandValidator _v = new();

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1_000_001)]
    public void Rejects_out_of_range(decimal amount)
        => _v.Validate(new CreateTopupRequestCommand(amount, null)).IsValid.ShouldBeFalse();

    [Theory]
    [InlineData("OMR", true)]
    [InlineData("USD", true)]
    [InlineData("omr", false)]
    [InlineData("OM", false)]
    [InlineData("123", false)]
    public void Validates_explicit_currency_code(string currency, bool expected)
        => _v.Validate(new CreateTopupRequestCommand(1m, null, currency)).IsValid.ShouldBe(expected);

    [Fact]
    public void Accepts_valid_amount()
        => _v.Validate(new CreateTopupRequestCommand(50m, "need credit")).IsValid.ShouldBeTrue();
}
