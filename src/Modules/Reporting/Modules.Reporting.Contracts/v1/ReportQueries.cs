using Mediator;

namespace GhaylAI.Modules.Reporting.Contracts.v1;

public sealed record ListReportsQuery : IQuery<List<ReportDefinition>>;
public sealed record ListReportUnitsQuery(string Id) : IQuery<List<ReportUnit>>;
public sealed record PreviewReportQuery(string Id, ReportParameters Parameters) : IQuery<ReportResult>;
public sealed record ExportReportQuery(string Id, string Format, ReportParameters Parameters) : IQuery<ReportFile>;
public sealed record ReportFile(byte[] Bytes, string MediaType);
