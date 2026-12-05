using GhaylAI.Framework.Persistence;
using GhaylAI.Modules.Billing.Contracts;
using GhaylAI.Modules.Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Billing.Data;

public sealed class BillingDbInitializer(
    BillingDbContext dbContext,
    ILogger<BillingDbInitializer> logger,
    IOptions<BillingCurrencyOptions> currencyOptions) : IDbInitializer
{
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        if ((await dbContext.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).Any())
        {
            await dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            logger.LogInformation("[Billing] applied migrations");
        }
    }

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        // Plans are a global catalogue (IGlobalEntity); seed defaults once. "free" backs the trial
        // fallback; keys align with QuotaOptions plan keys so quota limits resolve.
        if (await dbContext.Plans.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var currency = currencyOptions.Value.DefaultCurrency;
        dbContext.Plans.Add(BillingPlan.Create("free", "Free", currency, 0m, interval: PlanInterval.Monthly));
        dbContext.Plans.Add(BillingPlan.Create("pro", "Pro", currency, 29m, interval: PlanInterval.Monthly));
        dbContext.Plans.Add(BillingPlan.Create("pro-annual", "Pro (Annual)", currency, 29m,
            interval: PlanInterval.Yearly, annualPrice: 290m));
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        logger.LogInformation("[Billing] seeded default plans (free, pro, pro-annual)");
    }
}
