namespace GhaylAI.Modules.Multitenancy.Contracts;

public interface ITenantReportBrand
{
    Task<byte[]?> ReadLogoAsync(CancellationToken cancellationToken = default);
}
