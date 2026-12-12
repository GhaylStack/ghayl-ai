using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Reporting.Contracts.v1;
using Mediator;

namespace GhaylAI.Modules.Reporting.Features.v1.PreviewReport;

public sealed class PreviewReportQueryHandler(ReportService service) : IQueryHandler<PreviewReportQuery, ReportResult>
{
    public async ValueTask<ReportResult> Handle(PreviewReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var output = await service.ExecuteAsync(query.Id, query.Parameters, null, cancellationToken).ConfigureAwait(false);
        return output.Result!;
    }
}