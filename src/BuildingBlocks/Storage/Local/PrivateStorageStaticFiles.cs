using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace GhaylAI.Framework.Storage.Local;

/// <summary>Excludes the reserved private storage namespace from static-file delivery without moving existing objects.</summary>
internal sealed class PrivateStorageStaticFiles(IWebHostEnvironment environment)
    : IPostConfigureOptions<StaticFileOptions>
{
    public void PostConfigure(string? name, StaticFileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var proposal = environment.WebRootPath;
        var root = string.IsNullOrWhiteSpace(proposal) ? Path.Combine(environment.ContentRootPath, "wwwroot") : proposal;
        options.FileProvider = new StaticFiles(options.FileProvider ?? environment.WebRootFileProvider, Path.GetFullPath(root));
    }

    private sealed class StaticFiles(IFileProvider inner, string webRoot) : IFileProvider
    {
        private static readonly string PrivateDirectory = StorageVisibilityRoot.Private.TrimEnd('/');

        public IFileInfo GetFileInfo(string subpath)
        {
            if (IsPrivateSubpath(subpath)) return new NotFoundFileInfo(subpath);
            var file = inner.GetFileInfo(subpath);
            return file.PhysicalPath is { } physicalPath && IsPrivatePath(physicalPath) ? new NotFoundFileInfo(subpath) : file;
        }

        public IDirectoryContents GetDirectoryContents(string subpath) =>
            IsPrivateSubpath(subpath) ? NotFoundDirectoryContents.Singleton : inner.GetDirectoryContents(subpath);

        public IChangeToken Watch(string filter) => inner.Watch(filter);

        private bool IsPrivateSubpath(string subpath)
        {
            var separator = Path.DirectorySeparatorChar;
            var relative = subpath.Replace('\\', separator).Replace('/', separator).TrimStart(separator);
            try
            {
                return Path.IsPathRooted(relative) || IsPrivatePath(Path.GetFullPath(relative, webRoot));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return true;
            }
        }

        private bool IsPrivatePath(string fullPath)
        {
            var relative = Path.GetRelativePath(webRoot, fullPath);
            var firstSeparator = relative.IndexOf(Path.DirectorySeparatorChar, StringComparison.Ordinal);
            var firstSegment = firstSeparator < 0 ? relative : relative[..firstSeparator];
            return string.Equals(firstSegment.TrimEnd('.', ' '), PrivateDirectory, StringComparison.OrdinalIgnoreCase);
        }
    }
}
