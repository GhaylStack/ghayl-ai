using System.Net;
using System.Net.Http.Json;
using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Chat.Contracts.v1.DTOs;
using GhaylAI.Modules.Chat.Data;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Files.Data;
using GhaylAI.Modules.Identity.Domain;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Integration.Tests.Tests.Chat;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class ChatChannelFileAccessTests
{
    private const string ChatBasePath = "/api/v1/chat";
    private const string FilesBasePath = "/api/v1/files";

    private readonly GhaylWebApplicationFactory _factory;
    private readonly AuthHelper _auth;

    public ChatChannelFileAccessTests(GhaylWebApplicationFactory factory)
    {
        _factory = factory;
        _auth = new AuthHelper(factory);
    }

    [Fact]
    public async Task Send_uses_finalized_channel_metadata_and_rejects_unavailable_or_other_channel_files()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        Guid channel = await CreateChannelAsync(client, Unique("Source"));
        Guid other = await CreateChannelAsync(client, Unique("Other"));
        byte[] bytes = "Synthetic channel note."u8.ToArray();
        using var request = await client.PostAsJsonAsync($"{FilesBasePath}/upload-url", new
        {
            ownerType = "ChatChannel", ownerId = channel, fileName = "note.txt", contentType = "text/plain",
            sizeBytes = bytes.Length, visibility = 1, category = "Document",
        });
        request.EnsureSuccessStatusCode();
        var upload = await request.DeserializeAsync<PresignedUploadResponse>();
        var payload = new
        {
            body = "Attached note",
            attachments = new[] { new
            {
                fileAssetId = upload.FileAssetId, url = string.Empty, contentType = "application/octet-stream",
                fileName = "draft.txt", sizeBytes = 0L,
            } },
        };
        string path = $"{ChatBasePath}/channels/{channel}/messages";
        using var pending = await client.PostAsJsonAsync(path, payload);
        pending.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var storage = new HttpClient();
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        using var put = await storage.PutAsync(upload.UploadUrl, content);
        put.EnsureSuccessStatusCode();
        using var finalized = await client.PostAsync($"{FilesBasePath}/{upload.FileAssetId}/finalize", null);
        finalized.EnsureSuccessStatusCode();
        using var publish = await client.PatchAsJsonAsync($"{FilesBasePath}/{upload.FileAssetId}/visibility",
            new { visibility = Visibility.Public });
        publish.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var denied = await client.PostAsJsonAsync($"{ChatBasePath}/channels/{other}/messages", payload);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var otherHistory = await client.GetAsync($"{ChatBasePath}/channels/{other}/messages");
        (await otherHistory.DeserializeAsync<IReadOnlyList<MessageDto>>()).ShouldBeEmpty();

        using var sent = await client.PostAsJsonAsync(path, payload);
        sent.EnsureSuccessStatusCode();
        var message = await sent.DeserializeAsync<MessageDto>();
        var attachment = message.Attachments.Single();
        attachment.FileAssetId.ShouldBe(upload.FileAssetId);
        attachment.OriginalFileName.ShouldBe("note.txt");
        attachment.ContentType.ShouldBe("text/plain");
        attachment.SizeBytes.ShouldBe((long)bytes.Length);
        attachment.RequiresAuthorization.ShouldBeTrue();
        attachment.Url.ShouldBe($"{FilesBasePath}/{upload.FileAssetId}/content?inline=true");
        using var history = await client.GetAsync(path);
        var saved = (await history.DeserializeAsync<IReadOnlyList<MessageDto>>()).Single().Attachments.Single();
        saved.ShouldBe(attachment);

        using var secondSend = await client.PostAsJsonAsync(path, payload);
        secondSend.EnsureSuccessStatusCode();
        var secondMessage = await secondSend.DeserializeAsync<MessageDto>();
        using var firstDelete = await client.DeleteAsync($"{ChatBasePath}/messages/{message.Id}");
        firstDelete.EnsureSuccessStatusCode();

        using var afterFirstDelete = await client.GetAsync(path);
        var historyAfterDelete = await afterFirstDelete.DeserializeAsync<IReadOnlyList<MessageDto>>();
        var tombstone = historyAfterDelete.Single(m => m.Id == message.Id);
        tombstone.DeletedAtUtc.ShouldNotBeNull();
        tombstone.Attachments.ShouldBeEmpty();
        historyAfterDelete.Single(m => m.Id == secondMessage.Id).Attachments.Single()
            .ShouldBe(secondMessage.Attachments.Single());
        using var liveContent = await client.GetAsync(attachment.Url);
        liveContent.EnsureSuccessStatusCode();
        (await liveContent.Content.ReadAsByteArrayAsync()).ShouldBe(bytes);

        using var scope = _factory.Services.CreateScope();
        var chat = await RootDatabaseAsync<ChatDbContext>(scope);
        await using var writing = await chat.Database.BeginTransactionAsync();
        await chat.Database.ExecuteSqlAsync($"""
            SELECT "Id" FROM "chat"."Channels" WHERE "Id" = {channel} AND "TenantId" = {TestConstants.RootTenantId} FOR UPDATE
            """);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var lastDeletion = client.DeleteAsync($"{ChatBasePath}/messages/{secondMessage.Id}", timeout.Token);
        await WaitForBlockedRequestAsync(chat, lastDeletion, timeout.Token);
        await writing.CommitAsync();
        using var lastDelete = await lastDeletion;
        lastDelete.EnsureSuccessStatusCode();
        using var removedContent = await client.GetAsync(attachment.Url);
        removedContent.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var retained = await client.PostAsJsonAsync(path, payload);
        retained.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sending_file_waits_for_an_uncommitted_deletion(bool commitDeletion)
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var channel = await CreateChannelAsync(client, Unique("DeletingFile"));
        byte[] bytes = "Synthetic pending file change."u8.ToArray();
        using var ticket = await client.PostAsJsonAsync($"{FilesBasePath}/upload-url", new
        {
            ownerType = "ChatChannel", ownerId = channel, fileName = "change.txt", contentType = "text/plain",
            sizeBytes = bytes.Length, visibility = Visibility.Private, category = "Document",
        });
        var upload = await ticket.DeserializeAsync<PresignedUploadResponse>();
        using var storage = new HttpClient();
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        using var put = await storage.PutAsync(upload.UploadUrl, content);
        put.EnsureSuccessStatusCode();
        using var finalized = await client.PostAsync($"{FilesBasePath}/{upload.FileAssetId}/finalize", null);
        finalized.EnsureSuccessStatusCode();

        using var scope = _factory.Services.CreateScope();
        var db = await RootDatabaseAsync<FilesDbContext>(scope);
        await using var deletion = await db.Database.BeginTransactionAsync();
        var changed = await db.FileAssets.Where(f => f.Id == upload.FileAssetId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.IsDeleted, true).SetProperty(f => f.DeletedOnUtc, DateTimeOffset.UtcNow));
        changed.ShouldBe(1);

        var path = $"{ChatBasePath}/channels/{channel}/messages";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var payload = new
        {
            body = "File reference", attachments = new[] { new { fileAssetId = upload.FileAssetId, url = "",
                fileName = "change.txt", contentType = "text/plain", sizeBytes = bytes.Length } },
        };
        async Task ReleaseDeletionAsync(Task send)
        {
            await WaitForBlockedRequestAsync(db, send, timeout.Token);
            if (commitDeletion) await deletion.CommitAsync();
            else await deletion.RollbackAsync();
        }

        using var response = await SendWhileLockedAsync(() => client.PostAsJsonAsync(path, payload, timeout.Token), ReleaseDeletionAsync, timeout);
        response.StatusCode.ShouldBe(commitDeletion ? HttpStatusCode.NotFound : HttpStatusCode.OK);
        using var history = await client.GetAsync(path);
        var messages = await history.DeserializeAsync<IReadOnlyList<MessageDto>>();
        if (commitDeletion) messages.ShouldBeEmpty();
        else messages.Single().Attachments.Single().FileAssetId.ShouldBe(upload.FileAssetId);
    }

    [Fact]
    public async Task RequestUploadUrl_For_ChatChannel_Should_Reject_Public_Visibility()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var channelId = await CreateChannelAsync(client, Unique("PrivateFiles"));
        using var response = await client.PostAsJsonAsync($"{FilesBasePath}/upload-url", new
        {
            ownerType = "ChatChannel", ownerId = channelId, fileName = "note.txt", contentType = "text/plain",
            sizeBytes = 32, visibility = Visibility.Public, category = "Document",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RequestUploadUrl_For_ChatChannel_Should_Succeed_For_Member()
    {
        using var client = await _auth.CreateRootAdminClientAsync();
        var channelId = await CreateChannelAsync(client, Unique("AttachOk"));

        using var response = await client.PostAsJsonAsync($"{FilesBasePath}/upload-url", new
        {
            ownerType = "ChatChannel",
            ownerId = channelId,
            fileName = "note.txt",
            contentType = "text/plain",
            sizeBytes = 32,
            visibility = 1, // Private
            category = "Document",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RequestUploadUrl_For_ChatChannel_Should_Return_403_For_NonMember()
    {
        using var adminClient = await _auth.CreateRootAdminClientAsync();
        var channelId = await CreateChannelAsync(adminClient, Unique("Forbidden"));

        var (bobEmail, bobPassword) = await RegisterAndConfirmAsync(adminClient, "bob");
        using var bobClient = await _auth.CreateAuthenticatedClientAsync(bobEmail, bobPassword);

        using var response = await bobClient.PostAsJsonAsync($"{FilesBasePath}/upload-url", new
        {
            ownerType = "ChatChannel",
            ownerId = channelId,
            fileName = "note.txt",
            contentType = "text/plain",
            sizeBytes = 32,
            visibility = 1,
            category = "Document",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RequestUploadUrl_For_ChatChannel_Should_Return_403_When_OwnerId_Missing()
    {
        // Policy requires a channel ownerId — without it CanAttachAsync returns false.
        using var client = await _auth.CreateRootAdminClientAsync();

        using var response = await client.PostAsJsonAsync($"{FilesBasePath}/upload-url", new
        {
            ownerType = "ChatChannel",
            ownerId = (Guid?)null,
            fileName = "note.txt",
            contentType = "text/plain",
            sizeBytes = 32,
            visibility = 1,
            category = "Document",
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ─── helpers ─────────────────────────────────────────────────────

    private static async Task<T> RootDatabaseAsync<T>(IServiceScope scope) where T : DbContext
    {
        var services = scope.ServiceProvider;
        var tenant = await services.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync(TestConstants.RootTenantId);
        services.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        return services.GetRequiredService<T>();
    }

    private static async Task<HttpResponseMessage> SendWhileLockedAsync(Func<Task<HttpResponseMessage>> start,
        Func<Task, Task> release, CancellationTokenSource timeout)
    {
        var request = start();
        try
        {
            await release(request);
        }
        catch
        {
            await timeout.CancelAsync();
            try { (await request).Dispose(); }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                // Preserve the original failure while draining the cancelled request.
            }
            throw;
        }

        return await request;
    }

    private static async Task WaitForBlockedRequestAsync(DbContext db, Task request, CancellationToken ct)
    {
        // Release the deterministic synthetic writer only after PostgreSQL observes the wait.
        while (!await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM pg_stat_activity WHERE pg_backend_pid() = ANY(pg_blocking_pids(pid))
            """).AnyAsync(ct))
        {
            request.IsCompleted.ShouldBeFalse("The request must wait for the open transaction.");
            await Task.Delay(25, ct);
        }
    }

    private static string Unique(string prefix) => $"chat-{prefix}-{Guid.NewGuid().ToString("N")[..8]}";

    private static async Task<Guid> CreateChannelAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync($"{ChatBasePath}/channels", new
        {
            name,
            description = (string?)null,
            isPrivate = false,
        });
        return await response.DeserializeAsync<Guid>();
    }

    private async Task<(string email, string password)> RegisterAndConfirmAsync(HttpClient adminClient, string prefix)
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var email = $"{prefix}-{unique}@example.com";
        var userName = $"{prefix}{unique}";
        const string password = "Test@1234!";

        using var response = await adminClient.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/register", new
        {
            firstName = prefix,
            lastName = "Test",
            email,
            userName,
            password,
            confirmPassword = password,
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var registered = await response.DeserializeAsync<RegisterResult>();

        using var scope = _factory.Services.CreateScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<IMultiTenantStore<AppTenantInfo>>()
            .GetAsync(TestConstants.RootTenantId);
        scope.ServiceProvider.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext =
            new MultiTenantContext<AppTenantInfo>(tenant);
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<GhaylUser>>();
        var user = await userManager.FindByIdAsync(registered.UserId);
        user.ShouldNotBeNull();
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            (await userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        }

        return (email, password);
    }
}
