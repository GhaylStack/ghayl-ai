namespace GhaylAI.Modules.Auditing.Contracts;

/// <summary>
/// Settings bound from Auditing:Retention. The retention job validates the
/// configured windows and batch size before performing any deletions.
/// </summary>
public sealed class AuditRetentionOptions
{
    /// <summary>Allows the scheduled job to prune records. Disabled by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>UTC schedule for the job, initially 03:30 each day.</summary>
    public string Cron { get; set; } = "30 3 * * *";

    /// <summary>Requested number of records per deletion batch.</summary>
    public int DeleteBatchSize { get; set; } = 5_000;

    /// <summary>Number of days to keep activity events.</summary>
    public int ActivityRetentionDays { get; set; } = 30;

    /// <summary>Number of days to keep entity change events.</summary>
    public int EntityChangeRetentionDays { get; set; } = 90;

    /// <summary>Number of days to keep security events.</summary>
    public int SecurityRetentionDays { get; set; } = 365;

    /// <summary>Number of days to keep exception events.</summary>
    public int ExceptionRetentionDays { get; set; } = 180;
}
