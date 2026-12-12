using System.Net;
using System.Text;
using System.Text.Json;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge;
using GhaylAI.Modules.Knowledge.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace Knowledge.Tests;

public sealed class GenerationAdmissionTests
{
    private const string Busy = "The local model is busy. Try again shortly; document search remains available.";
    private const string Answer = """{"answer":"Supported [1]","citationNumbers":[1],"evidenceStatus":"supported"}""";

    [Fact]
    public async Task Shared_admission_rejects_overload_and_keeps_availability_probe_independent()
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var blocked = new BlockingHandler();
        using var firstHttp = new HttpClient(blocked, disposeHandler: false);
        using var first = new LocalModelChatClient(firstHttp, options, admission);
        using var immediate = new ImmediateHandler();
        using var secondHttp = new HttpClient(immediate, disposeHandler: false);
        using var second = new LocalModelChatClient(secondHttp, options, admission);
        var ct = TestContext.Current.CancellationToken;
        await VerifyOverloadAsync(first);
        (await Ask(second, ct)).Text.ShouldBe(Answer);
        immediate.PostCount.ShouldBe(1);

        async Task VerifyOverloadAsync(LocalModelChatClient activeClient)
        {
            var pending = Ask(activeClient, ct);
            try
            {
                await blocked.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
                var error = await Should.ThrowAsync<CustomException>(() => Ask(second, ct));
                error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
                error.MessageKey.ShouldBe(Busy);
                immediate.PostCount.ShouldBe(0);
                (await second.IsAvailableAsync(ct)).ShouldBeTrue();
                immediate.PostCount.ShouldBe(0);
            }
            finally
            {
                blocked.Release.TrySetResult(true);
                await pending;
            }
        }
    }

    [Fact]
    public async Task Caller_cancellation_releases_the_slot_without_retrying_provider()
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var blocked = new BlockingHandler();
        using var firstHttp = new HttpClient(blocked, disposeHandler: false);
        using var first = new LocalModelChatClient(firstHttp, options, admission);
        using var immediate = new ImmediateHandler();
        using var secondHttp = new HttpClient(immediate, disposeHandler: false);
        using var second = new LocalModelChatClient(secondHttp, options, admission);
        var ct = TestContext.Current.CancellationToken;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await VerifyCancellationAsync(first);
        (await Ask(second, ct)).Text.ShouldBe(Answer);
        blocked.PostCount.ShouldBe(1);
        immediate.PostCount.ShouldBe(1);

        async Task VerifyCancellationAsync(LocalModelChatClient activeClient)
        {
            var pending = Ask(activeClient, cancel.Token);
            try
            {
                await blocked.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
                await cancel.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), ct));
            }
            finally
            {
                await cancel.CancelAsync();
                blocked.Release.TrySetResult(true);
                // Drain the operation before disposing its resources, even if the entry wait failed.
                try { await pending; }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    // Cancellation is the expected terminal state during cleanup.
                }
            }
        }
    }

    [Theory]
    [InlineData("http-error")]
    [InlineData("invalid-json")]
    [InlineData("transport-error")]
    public async Task Provider_failures_release_admission(string failure)
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var failed = new ImmediateHandler(failure);
        using var firstHttp = new HttpClient(failed, disposeHandler: false);
        using var first = new LocalModelChatClient(firstHttp, options, admission);
        using var healthy = new ImmediateHandler();
        using var secondHttp = new HttpClient(healthy, disposeHandler: false);
        using var second = new LocalModelChatClient(secondHttp, options, admission);
        var ct = TestContext.Current.CancellationToken;
        var error = await Should.ThrowAsync<CustomException>(() => Ask(first, ct));
        error.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        failed.PostCount.ShouldBe(1);
        (await Ask(second, ct)).Text.ShouldBe(Answer);
        healthy.PostCount.ShouldBe(1);
    }

    [Fact]
    public async Task Already_cancelled_request_never_reserves_or_sends()
    {
        var options = Options.Create(new KnowledgeOptions());
        var admission = new GenerationAdmission(options);
        using var handler = new ImmediateHandler();
        using var clientHttp = new HttpClient(handler, disposeHandler: false);
        using var client = new LocalModelChatClient(clientHttp, options, admission);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ask(client, new CancellationToken(true)));
        handler.PostCount.ShouldBe(0);
        (await Ask(client, TestContext.Current.CancellationToken)).Text.ShouldBe(Answer);
        handler.PostCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(99, 4)]
    public void Limits_are_bounded_and_capacity_is_reusable(int configured, int expected)
    {
        var admission = new GenerationAdmission(Options.Create(new KnowledgeOptions
        {
            Generation = new GenerationOptions { MaxConcurrentRequests = configured },
        }));
        var ct = TestContext.Current.CancellationToken;
        for (int i = 0; i < expected; i++) admission.Enter(ct);
        try
        {
            Should.Throw<CustomException>(() => admission.Enter(ct)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            for (int i = 0; i < expected; i++) admission.Exit();
        }
        admission.Enter(ct);
        admission.Exit();
    }

    [Fact]
    public void Knowledge_module_binds_capacity_and_shares_admission_across_scopes()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            EnvironmentName = Environments.Production,
        });
        builder.Configuration["Knowledge:Generation:MaxConcurrentRequests"] = "2";
        new KnowledgeModule().ConfigureServices(builder);
        using var host = builder.Build();
        using var first = host.Services.CreateScope();
        using var second = host.Services.CreateScope();
        var firstAdmission = first.ServiceProvider.GetRequiredService<GenerationAdmission>();
        var secondAdmission = second.ServiceProvider.GetRequiredService<GenerationAdmission>();
        ReferenceEquals(firstAdmission, secondAdmission).ShouldBeTrue();
        first.ServiceProvider.GetRequiredService<IChatClient>().ShouldBeOfType<LocalModelChatClient>();
        second.ServiceProvider.GetRequiredService<IChatClient>().ShouldBeOfType<LocalModelChatClient>();
        var ct = TestContext.Current.CancellationToken;
        firstAdmission.Enter(ct);
        secondAdmission.Enter(ct);
        try
        {
            Should.Throw<CustomException>(() => firstAdmission.Enter(ct)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            secondAdmission.Exit();
            firstAdmission.Exit();
        }
    }

    private static Task<ChatResponse> Ask(LocalModelChatClient client, CancellationToken ct) =>
        client.GetResponseAsync([new(ChatRole.User, "Synthetic question")], cancellationToken: ct);

    private static HttpResponseMessage JsonResponse(string payload, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage AnswerResponse() => JsonResponse(JsonSerializer.Serialize(new
    {
        choices = new[] { new { finish_reason = "stop", message = new { role = "assistant", content = Answer } } },
    }));

    private sealed class BlockingHandler : HttpMessageHandler
    {
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int PostCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            PostCount++;
            Entered.TrySetResult(true);
            await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return AnswerResponse();
        }
    }

    private sealed class ImmediateHandler(string? failure = null) : HttpMessageHandler
    {
        public int PostCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.Method == HttpMethod.Get)
                return Task.FromResult(JsonResponse("""{"data":[{"id":"ghayl-local"}]}"""));
            PostCount++;
            if (failure == "transport-error")
                return Task.FromException<HttpResponseMessage>(new HttpRequestException("Synthetic transport failure"));

            Func<HttpResponseMessage> createResponse = failure switch
            {
                "http-error" => () => JsonResponse("{}", HttpStatusCode.ServiceUnavailable),
                "invalid-json" => () => JsonResponse("not json"),
                _ => AnswerResponse,
            };
            return Task.FromResult(createResponse());
        }
    }
}
