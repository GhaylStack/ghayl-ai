namespace GhaylAI.Modules.Automation;

public sealed class AutomationOptions
{
    public string[] AllowedRoots { get; set; } = [];
    public LocalSourceOptions[] LocalSources { get; set; } = [];
    public int MaxFilesPerSync { get; set; } = 100;
    public long MaxTotalBytesPerSync { get; set; } = 32 * 1024 * 1024;
    public int MaxDirectoryDepth { get; set; } = 4;
    public int MaxWorkflowSteps { get; set; } = 8;
    public int ExecutionTimeoutSeconds { get; set; } = 600;
}

public sealed class LocalSourceOptions
{
    public string Id { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string[] TenantIds { get; set; } = [];
}
