using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Reporting.Contracts.v1;
using Mediator;

namespace GhaylAI.Modules.Reporting.Features.v1.ExportReport;

public sealed class ExportReportQueryHandler(ReportService service) : IQueryHandler<ExportReportQuery, ReportFile>
{
    public async ValueTask<ReportFile> Handle(ExportReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var output = await service.ExecuteAsync(query.Id, query.Parameters, query.Format, cancellationToken).ConfigureAwait(false);
        return new(output.Bytes!, output.ContentType!);
    }
}