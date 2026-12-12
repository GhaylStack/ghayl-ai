using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Shared.Multitenancy;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;

namespace GhaylAI.Modules.Tickets.Sla;

public sealed class TicketSlaJob(IServiceScopeFactory scopes)
{
    [AutomaticRetry(Attempts = 3)]
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        using var directory = scopes.CreateScope();
        var store = directory.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>();
        var tenants = await store.GetAllAsync().ConfigureAwait(false);
        List<Exception> failures = [];
        foreach (var tenant in tenants.Where(t => t.IsActive))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await RunTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add(new InvalidOperationException($"SLA scan failed for tenant {tenant.Id}.", ex));
            }
        }
        if (failures.Count != 0) throw new AggregateException(failures);
    }

    private async Task RunTenantAsync(AppTenantInfo tenant, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        await scope.ServiceProvider.GetRequiredService<TicketSlaScanner>().ScanAsync(ct).ConfigureAwait(false);
    }
}
