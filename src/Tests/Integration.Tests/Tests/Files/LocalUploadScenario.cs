using GhaylAI.Framework.Storage;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Files.Contracts;
using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Integration.Tests.Tests.Files;

// One child host and one sign-in for this class. The collection serializes use of the shared database.
public sealed class LocalUploadScenario : IAsyncLifetime
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("ghayl-upload-contract-");
    private readonly GhaylWebApplicationFactory _factory;
    private readonly WebApplicationFactory<Program> _app;

    internal HttpClient Owner { get; private set; } = null!;
    internal HttpClient Anonymous { get; private set; } = null!;
    internal IServiceProvider Services => _app.Services;
    internal AttachmentPolicy Policy { get; } = new();

    public LocalUploadScenario(GhaylWebApplicationFactory factory)
    {
        _factory = factory;
        _app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseWebRoot(_root.FullName);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStorageService>();
                services.AddHeroLocalFileStorage();
                services.AddScoped<IFileAccessPolicy>(_ => Policy);
            });
        });
    }

    public async ValueTask InitializeAsync()
    {
        var token = await new AuthHelper(_factory).GetRootAdminTokenAsync(TestContext.Current.CancellationToken);
        Owner = CreateClient(token);
        Anonymous = CreateClient(null);
    }

    public async ValueTask DisposeAsync()
    {
        Owner?.Dispose();
        Anonymous?.Dispose();
        try
        {
            await _app.DisposeAsync();
        }
        finally
        {
            _root.Delete(recursive: true);
        }
    }

    internal HttpClient CreateClient(TokenResult? token)
    {
        var client = _app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("tenant", TestConstants.RootTenantId);
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        }

        return client;
    }

    internal HashSet<string> FilesOnDisk() =>
        Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories).ToHashSet(StringComparer.Ordinal);

    // Only the streaming case reserves this owner type. The first attachment check after arming
    // lets the client finish its request, with permission withdrawn before the last byte.
    internal sealed class AttachmentPolicy : IFileAccessPolicy
    {
        private readonly TaskCompletionSource _allowed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _armed;
        private volatile bool _revoked;

        public string OwnerType => "ContractAttachment";
        internal bool Denied { get; private set; }

        internal HttpContent RevokeDuringUpload(byte[] bytes, CancellationToken ct)
        {
            _armed = true;
            return new SplitContent(bytes, this, ct);
        }

        public Task<bool> CanAttachAsync(Guid? ownerId, string currentUserId, CancellationToken cancellationToken)
        {
            bool permit = !_revoked;
            if (_armed && permit)
            {
                _allowed.TrySetResult();
            }

            Denied = !permit;
            return Task.FromResult(permit);
        }

        public Task<bool> CanReadAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) =>
            Task.FromResult(context.CreatedByUserId == currentUserId);

        public Task<bool> CanDeleteAsync(FileAccessContext context, string currentUserId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        private sealed class SplitContent(byte[] bytes, AttachmentPolicy policy, CancellationToken ct) : HttpContent
        {
            protected override bool TryComputeLength(out long length)
            {
                length = bytes.Length;
                return true;
            }

            protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            {
                await stream.WriteAsync(bytes.AsMemory(0, 1), ct);
                await stream.FlushAsync(ct);
                await policy._allowed.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
                policy._revoked = true;
                await stream.WriteAsync(bytes.AsMemory(1), ct);
            }
        }
    }
}
