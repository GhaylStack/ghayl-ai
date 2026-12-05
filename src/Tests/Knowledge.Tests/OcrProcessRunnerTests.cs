using System.Diagnostics;
using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Services;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class OcrProcessRunnerTests
{
    public static bool UnixAvailable => !OperatingSystem.IsWindows();

    [Fact]
    public async Task Missing_native_tool_returns_a_sanitized_unavailable_error()
    {
        var runner = new OcrProcessRunner();
        string name = "ghayl-missing-ocr-" + Guid.NewGuid().ToString("N");
        var failure = await Should.ThrowAsync<CustomException>(() => runner.RunAsync(
            new(name, ["--version"], Path.GetTempPath(), 1000, TimeSpan.FromSeconds(1)), CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        failure.Message.ShouldNotContain(name);
    }

    [Fact(SkipUnless = nameof(UnixAvailable), Skip = "The controlled native process fixture uses a Unix shell.")]
    public async Task Excessive_stdout_terminates_the_child_instead_of_buffering_unbounded_text()
    {
        var watch = Stopwatch.StartNew();
        var failure = await Should.ThrowAsync<CustomException>(() => new OcrProcessRunner().RunAsync(
            new("sh", ["-c", "printf '%04096d' 0; sleep 30"], Path.GetTempPath(), 32, TimeSpan.FromSeconds(10)), CancellationToken.None));
        failure.Message.ShouldContain("extraction limit");
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact(SkipUnless = nameof(UnixAvailable), Skip = "The controlled native process fixture uses a Unix shell.")]
    public async Task Native_timeout_stops_the_process_and_returns_an_explicit_failure()
    {
        var watch = Stopwatch.StartNew();
        var failure = await Should.ThrowAsync<CustomException>(() => new OcrProcessRunner().RunAsync(
            new("sh", ["-c", "sleep 30"], Path.GetTempPath(), 1000, TimeSpan.FromMilliseconds(150)), CancellationToken.None));
        failure.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        failure.Message.ShouldContain("timed out");
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact(SkipUnless = nameof(UnixAvailable), Skip = "The controlled native process fixture uses a Unix shell.")]
    public async Task Oversized_native_output_file_is_detected_while_the_process_is_running()
    {
        string workspace = Directory.CreateTempSubdirectory("ghayl-ocr-test-").FullName;
        try
        {
            string file = Path.Combine(workspace, "page.png");
            var watch = Stopwatch.StartNew();
            var failure = await Should.ThrowAsync<CustomException>(() => new OcrProcessRunner().RunAsync(
                new("sh", ["-c", "printf '%04096d' 0 > \"$1\"; sleep 30", "ocr-test", file], workspace, 1000,
                    TimeSpan.FromSeconds(10), file, 1024), CancellationToken.None));
            failure.Message.ShouldContain("file limit");
            watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
        }
        finally { Directory.Delete(workspace, recursive: true); }
    }
}
