using System.Text;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class OcrConfigurationTests
{
    [Theory]
    [InlineData("[\"ara\",\"eng\"]", "ara+eng")]
    [InlineData("[\"eng\"]", "eng")]
    [InlineData("[\"ara\"]", "ara")]
    [InlineData("[\"eng\",\"ara\"]", "eng+ara")]
    public async Task Host_binding_uses_the_exact_configured_languages_for_capability_and_recognition(
        string languagesJson, string expectedLanguages)
    {
        ArgumentNullException.ThrowIfNull(expectedLanguages);
        string[] expected = expectedLanguages.Split('+');
        var runner = new OcrServiceTests.FakeOcrRunner
        {
            LanguageOutput = string.Join('\n', expected),
        };
        using var host = CreateHost("{\"Enabled\":true,\"Languages\":" + languagesJson + "}", runner);
        var settings = host.Services.GetRequiredService<IOptions<KnowledgeOptions>>();
        settings.Value.Ocr.Languages.ShouldBe(expected);

        var service = host.Services.GetRequiredService<ILocalOcrService>();
        var status = await service.GetCapabilitiesAsync(CancellationToken.None);
        status.Enabled.ShouldBeTrue();
        status.ImagesAvailable.ShouldBeTrue();
        status.ScannedPdfAvailable.ShouldBeTrue();
        status.Languages.ShouldBe(expected);
        status.Reason.ShouldBeNull();

        (await service.ExtractImageAsync(OcrServiceTests.PixelPng(), ".png", CancellationToken.None))
            .ShouldBe(runner.Recognized);
        runner.Commands.Single(command => command.Arguments.Contains("stdout"))
            .Arguments.ShouldContain(expectedLanguages);
    }

    [Fact]
    public async Task Omitting_languages_keeps_Arabic_and_English_defaults()
    {
        var runner = new OcrServiceTests.FakeOcrRunner();
        using var host = CreateHost("{\"Enabled\":true}", runner);
        host.Services.GetRequiredService<IOptions<KnowledgeOptions>>().Value.Ocr.Languages
            .ShouldBe(new[] { "ara", "eng" });
        var status = await host.Services.GetRequiredService<ILocalOcrService>()
            .GetCapabilitiesAsync(CancellationToken.None);
        status.ImagesAvailable.ShouldBeTrue();
        status.ScannedPdfAvailable.ShouldBeTrue();
        status.Languages.ShouldBe(new[] { "ara", "eng" });
    }

    [Fact]
    public async Task Omitting_OCR_settings_keeps_the_feature_disabled_and_default_languages()
    {
        var runner = new OcrServiceTests.FakeOcrRunner();
        using var host = CreateHost(null, runner);
        var settings = host.Services.GetRequiredService<IOptions<KnowledgeOptions>>().Value.Ocr;
        settings.Enabled.ShouldBeFalse();
        settings.Languages.ShouldBe(new[] { "ara", "eng" });
        var status = await host.Services.GetRequiredService<ILocalOcrService>()
            .GetCapabilitiesAsync(CancellationToken.None);
        status.Reason.ShouldBe("ocr_disabled");
        runner.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[\"fra\"]")]
    [InlineData("[\"ara\",\"ara\"]")]
    [InlineData("[\"ara\",\"eng\",\"eng\"]")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task Invalid_bound_languages_are_rejected_before_any_native_command(string languagesJson)
    {
        var runner = new OcrServiceTests.FakeOcrRunner();
        using var host = CreateHost("{\"Enabled\":true,\"Languages\":" + languagesJson + "}", runner);
        var status = await host.Services.GetRequiredService<ILocalOcrService>()
            .GetCapabilitiesAsync(CancellationToken.None);
        status.Enabled.ShouldBeTrue();
        status.ImagesAvailable.ShouldBeFalse();
        status.ScannedPdfAvailable.ShouldBeFalse();
        status.Reason.ShouldBe("invalid_configuration");
        runner.Commands.ShouldBeEmpty();
    }

    private static IHost CreateHost(string? ocrJson, OcrServiceTests.FakeOcrRunner runner)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            EnvironmentName = Environments.Production,
        });
        string configurationJson = ocrJson is null ? "{}" : "{\"Knowledge\":{\"Ocr\":" + ocrJson + "}}";
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(configurationJson));
        builder.Configuration.AddJsonStream(json);
        new KnowledgeModule().ConfigureServices(builder);
        builder.Services.AddSingleton<IOcrProcessRunner>(runner);
        return builder.Build();
    }
}
