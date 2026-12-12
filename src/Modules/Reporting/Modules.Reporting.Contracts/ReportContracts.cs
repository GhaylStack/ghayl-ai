using System.Text.Json.Serialization;

namespace GhaylAI.Modules.Reporting.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportParameters(DateOnly? From = null, DateOnly? To = null, Guid? UnitId = null,
    string? Status = null, string? Priority = null, int Page = 1, int? PageSize = null)
{
    [JsonIgnore]
    public DateTime? FromUtc => From?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    [JsonIgnore]
    public DateTime? UntilUtc => To?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
}

public sealed record ReportColumn(string Key, string Label, string Type);
public sealed record ReportDefinition(string Id, string Name, string Description, IReadOnlyList<string> Permissions,
    string[] Filters, ReportColumn[] Columns, string[] Formats, int MaxPreviewSize, int MaxExportRows);
public sealed record ReportUnit(Guid Id, string Name);
public sealed record ReportScopeMember(Guid UserId, Guid UnitId, string UnitName);
public sealed record ReportDirectoryScope(bool AllUsers, IReadOnlyList<ReportScopeMember> Memberships);
public interface IReportDirectoryScope
{
    Task<ReportDirectoryScope> ReadAsync(Guid? unitId, int limit, CancellationToken cancellationToken = default);
}
public sealed record ReportWindow(int Offset, int Size, int ScopeLimit);
public sealed record ReportTotal(string Label, decimal Value);
public sealed record ReportResult(IReadOnlyList<object?[]> Rows, long TotalCount, IReadOnlyList<ReportTotal> Totals);
public interface IReportDataProvider
{
    string Id { get; }
    IReadOnlyList<string> Permissions { get; }
    Task<ReportResult> ReadAsync(ReportParameters parameters, ReportWindow window, CancellationToken cancellationToken = default);
}

public sealed record ReportDocument(ReportDefinition Definition, ReportParameters Parameters, ReportResult Result,
    string TenantName, string LogoDataUri, string Culture, DateTime GeneratedAtUtc);
public interface IReportRenderer
{
    string Format { get; }
    string MediaType { get; }
    Task<byte[]> RenderAsync(ReportDocument document, CancellationToken cancellationToken = default);
}

public sealed class ReportLimitException : Exception
{
    public ReportLimitException() { }
    public ReportLimitException(string message) : base(message) { }
    public ReportLimitException(string message, Exception innerException) : base(message,innerException) { }
}
public sealed class ReportParameterException : Exception
{
    public ReportParameterException() { }
    public ReportParameterException(string message) : base(message) { }
    public ReportParameterException(string message, Exception innerException) : base(message,innerException) { }
}
