using GhaylAI.Modules.Automation.Contracts;
using GhaylAI.Modules.Knowledge;
using Microsoft.Extensions.Options;

namespace GhaylAI.Modules.Automation.Services;

internal sealed record ApprovedSourceFile(string FullPath, string RelativePath, long Length);

/// <summary>Only operator-configured, tenant-bound roots are accepted; request values never become filesystem paths.</summary>
public sealed class LocalSourcePolicy(IOptions<AutomationOptions> options, IOptions<KnowledgeOptions> knowledgeOptions)
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".pdf", ".docx" };
    private static readonly string[] SensitiveNames = ["appsettings", "credentials", "secrets", "password", "private-key", "id_rsa", "id_ed25519", "web.config"];

    internal IReadOnlyList<SourceDto> List(string tenant) => options.Value.LocalSources
        .Where(s => s.TenantIds.Contains(tenant, StringComparer.Ordinal))
        .GroupBy(s => s.Id, StringComparer.Ordinal).Where(g => g.Count() == 1)
        .Select(g => new SourceDto(g.Key, g.First().Label)).ToArray();

    internal string Resolve(string tenant, string sourceId)
    {
        var candidates = options.Value.LocalSources.Where(s => s.Id == sourceId && s.TenantIds.Contains(tenant, StringComparer.Ordinal)).ToArray();
        if (candidates.Length != 1 || string.IsNullOrWhiteSpace(sourceId) || sourceId.Length > 80)
            throw AutomationErrors.Invalid("automation_source_unavailable");
        string path = candidates[0].Path;
        if (!Path.IsPathFullyQualified(path)) throw AutomationErrors.Invalid("automation_source_unavailable");
        string full = Path.GetFullPath(path);
        bool allowed = options.Value.AllowedRoots.Any(root => Path.IsPathFullyQualified(root) && IsWithin(Path.GetFullPath(root), full));
        if (!allowed || !Directory.Exists(full)) throw AutomationErrors.Invalid("automation_source_unavailable");
        CheckNoLinks(full);
        return full;
    }

    internal IReadOnlyList<ApprovedSourceFile> Scan(string tenant, string sourceId, CancellationToken ct)
    {
        string root = Resolve(tenant, sourceId);
        var files = new List<ApprovedSourceFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root, 0));
        int entries = 0;
        long total = 0;
        while (pending.TryPop(out var directory))
        {
            ct.ThrowIfCancellationRequested();
            CheckNoLinks(directory.Path);
            foreach (string path in Directory.EnumerateFileSystemEntries(directory.Path))
            {
                ct.ThrowIfCancellationRequested();
                if (++entries > 2000) throw AutomationErrors.Invalid("automation_source_entry_limit");
                string name = Path.GetFileName(path);
                if (name.StartsWith('.', StringComparison.Ordinal) || SensitiveNames.Any(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase))) continue;
                if (!IsWithin(root, path)) throw AutomationErrors.Invalid("automation_source_path_rejected");
                CheckNoLinks(path);
                var attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (directory.Depth >= Math.Clamp(options.Value.MaxDirectoryDepth, 0, 8))
                        throw AutomationErrors.Invalid("automation_source_depth_limit");
                    pending.Push((path, directory.Depth + 1));
                    continue;
                }
                if (!Extensions.Contains(Path.GetExtension(path))) continue;
                string relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if (relative.Length > 1024 || !seen.Add(relative)) throw AutomationErrors.Invalid("automation_source_duplicate_path");
                long length = new FileInfo(path).Length;
                if (length <= 0 || length > Math.Min(knowledgeOptions.Value.MaxUploadBytes, 8 * 1024 * 1024))
                    throw AutomationErrors.Invalid("automation_source_file_size");
                total += length;
                if (files.Count >= Math.Clamp(options.Value.MaxFilesPerSync, 1, 100) ||
                    total > Math.Clamp(options.Value.MaxTotalBytesPerSync, 1, 64 * 1024 * 1024))
                    throw AutomationErrors.Invalid("automation_source_size_limit");
                files.Add(new(path, relative, length));
            }
        }
        return files.OrderBy(f => f.RelativePath, StringComparer.Ordinal).ToArray();
    }

    internal async Task<byte[]> ReadAsync(string tenant, string sourceId, ApprovedSourceFile file, CancellationToken ct)
    {
        string root = Resolve(tenant, sourceId);
        if (!IsWithin(root, file.FullPath) || Path.GetRelativePath(root, file.FullPath).Replace(Path.DirectorySeparatorChar, '/') != file.RelativePath)
            throw AutomationErrors.Invalid("automation_source_path_rejected");
        CheckNoLinks(file.FullPath);
        await using var stream = new FileStream(file.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous);
        CheckNoLinks(file.FullPath);
        if (stream.Length != file.Length) throw AutomationErrors.Conflict("automation_source_changed");
        var bytes = new byte[checked((int)file.Length)];
        await stream.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw AutomationErrors.Conflict("automation_source_changed");
        return bytes;
    }

    internal static bool IsWithin(string root, string path)
    {
        string relative = Path.GetRelativePath(root, Path.GetFullPath(path));
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void CheckNoLinks(string path)
    {
        FileSystemInfo? current = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        while (current is not null)
        {
            current.Refresh();
            if (current.LinkTarget is not null || (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw AutomationErrors.Invalid("automation_source_link_rejected");
            current = current is DirectoryInfo directory ? directory.Parent : ((FileInfo)current).Directory;
        }
    }
}
