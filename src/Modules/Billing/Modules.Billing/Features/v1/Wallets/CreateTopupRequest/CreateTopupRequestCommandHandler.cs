using System.Net;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Core.Domain;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Billing.Contracts.v1.Wallets;
using GhaylAI.Modules.Billing.Data;
using GhaylAI.Modules.Billing.Domain;
using GhaylAI.Modules.Billing.Localization;
using GhaylAI.Modules.Billing.Services;
using Mediator;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Billing.Features.v1.Wallets.CreateTopupRequest;

public sealed class CreateTopupRequestCommandHandler(
    BillingDbContext db,
    IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor,
    ICurrentUser currentUser,
    IBillingService billingService,
    IOptions<BillingCurrencyOptions> currencyOptions)
    : ICommandHandler<CreateTopupRequestCommand, Guid>
{
    public async ValueTask<Guid> Handle(CreateTopupRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // BillingDbContext is not tenant-filtered; resolve caller's own tenant and scope strictly to it.
        var tenantId = tenantAccessor.MultiTenantContext?.TenantInfo?.Id
            ?? throw new UnauthorizedException("Tenant context is required.").Localized("Error.TenantContextRequired");

        // Existing wallets (and outstanding pre-upgrade requests) determine the currency.
        // Old clients submitted an amount only, implicitly USD. Never interpret that as OMR.
        var wallet = await billingService.GetOrCreateWalletAsync(
            tenantId, currencyOptions.Value.DefaultCurrency, cancellationToken).ConfigureAwait(false);
        var requestedCurrency = command.Currency ?? "USD";
        if (!string.Equals(wallet.Currency, requestedCurrency, StringComparison.Ordinal))
        {
            throw new CustomException("The requested currency does not match the wallet currency.",
                errors: null, HttpStatusCode.Conflict)
                .Localized<BillingResources>("Billing.TopupCurrencyMismatch", requestedCurrency, wallet.Currency);
        }

        var digits = Money.FractionDigits(wallet.Currency);
        if (decimal.Round(command.Amount, digits, MidpointRounding.AwayFromZero) != command.Amount)
        {
            throw new CustomException("The top-up amount has too many decimal places for the wallet currency.",
                errors: null, HttpStatusCode.BadRequest)
                .Localized<BillingResources>("Billing.TopupAmountPrecision", wallet.Currency, digits);
        }

        var requestedBy = currentUser.IsAuthenticated() ? currentUser.GetUserId().ToString() : null;
        var request = TopupRequest.Create(tenantId, command.Amount, wallet.Currency, command.Note, requestedBy);
        db.TopupRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }
}
