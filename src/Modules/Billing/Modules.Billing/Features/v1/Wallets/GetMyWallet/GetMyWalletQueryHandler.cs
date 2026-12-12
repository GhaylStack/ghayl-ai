using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Billing.Contracts.Dtos;
using GhaylAI.Modules.Billing.Contracts.v1.Wallets;
using GhaylAI.Modules.Billing.Mappings;
using GhaylAI.Modules.Billing.Services;
using Mediator;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Billing.Features.v1.Wallets.GetMyWallet;

public sealed class GetMyWalletQueryHandler(
    IBillingService billingService,
    IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor,
    IOptions<BillingCurrencyOptions> currencyOptions)
    : IQueryHandler<GetMyWalletQuery, WalletDto>
{
    public async ValueTask<WalletDto> Handle(GetMyWalletQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // BillingDbContext is not tenant-filtered; resolve caller's own tenant and scope strictly to it.
        var tenantId = tenantAccessor.MultiTenantContext?.TenantInfo?.Id
            ?? throw new UnauthorizedException("Tenant context is required.").Localized("Error.TenantContextRequired");

        var wallet = await billingService.GetOrCreateWalletAsync(tenantId, currencyOptions.Value.DefaultCurrency, cancellationToken).ConfigureAwait(false);
        return wallet.ToDto();
    }
}
