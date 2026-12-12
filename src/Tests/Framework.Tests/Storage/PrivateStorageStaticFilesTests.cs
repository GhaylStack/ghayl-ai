using GhaylAI.Framework.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Framework.Tests.Storage;

public sealed class PrivateStorageStaticFilesTests
{
    [Fact]
    public void Local_storage_excludes_private_files_but_keeps_public_and_legacy_static_files()
    {
        var path = Directory.CreateTempSubdirectory("ghayl-static-files-").FullName;
        try
        {
            foreach (var directory in new[] { "private", "public", "uploads" })
            {
                Directory.CreateDirectory(Path.Combine(path, directory));
                File.WriteAllText(Path.Combine(path, directory, "sample.txt"), "Synthetic fixture");
            }
            File.WriteAllText(Path.Combine(path, "health.txt"), "Static asset");

            using var original = new PhysicalFileProvider(path);
            var environment = Substitute.For<IWebHostEnvironment>();
            environment.WebRootPath.Returns(path);
            environment.WebRootFileProvider.Returns(original);
            var services = new ServiceCollection();
            services.AddOptions();
            services.AddSingleton(environment);
            services.AddHeroLocalFileStorage();
            using var provider = services.BuildServiceProvider();

            var files = provider.GetRequiredService<IOptions<StaticFileOptions>>().Value.FileProvider;
            files.ShouldNotBeNull();
            files.GetFileInfo("/private/sample.txt").Exists.ShouldBeFalse();
            files.GetFileInfo("/public/sample.txt").Exists.ShouldBeTrue();
            files.GetFileInfo("/uploads/sample.txt").Exists.ShouldBeTrue();
            files.GetFileInfo("/health.txt").Exists.ShouldBeTrue();
            File.Exists(Path.Combine(path, "private", "sample.txt")).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
