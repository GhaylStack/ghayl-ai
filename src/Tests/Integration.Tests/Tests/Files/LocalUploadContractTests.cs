using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Identity.Authorization;
using GhaylAI.Modules.Auditing.Contracts;
using GhaylAI.Modules.Files.Contracts.Authorization;
using GhaylAI.Modules.Files.Contracts.v1.Commands;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;

namespace Integration.Tests.Tests.Files;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class LocalUploadContractTests(GhaylWebApplicationFactory factory, LocalUploadScenario local)
    : IClassFixture<LocalUploadScenario>
{
    private const string Files = "/api/v1/files";
    private const string MediaType = "text/plain";
    private const string Validator = "If-Match";
    private const string PersonalOwner = "MyFiles";
    private static readonly byte[] Payload = "synthetic local upload"u8.ToArray();

    [Fact]
    public void Local_upload_has_one_named_put_with_upload_permission_and_no_body_previews()
    {
        var routes = local.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
        var route = routes.Single(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "PutLocalFileUpload");
        var methods = route.Metadata.GetMetadata<IHttpMethodMetadata>();
        methods.ShouldNotBeNull();
        methods.HttpMethods.ShouldHaveSingleItem().ShouldBe(HttpMethod.Put.Method);
        routes.Count(e => string.Equals(e.RoutePattern.RawText, route.RoutePattern.RawText, StringComparison.OrdinalIgnoreCase)
            && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(HttpMethod.Put.Method) == true).ShouldBe(1);
        route.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull();
        var permissions = route.Metadata.GetOrderedMetadata<IRequiredPermissionMetadata>()
            .SelectMany(m => m.RequiredPermissions).ToHashSet(StringComparer.Ordinal);
        permissions.SetEquals([FilesPermissions.Upload]).ShouldBeTrue();
        var audit = route.Metadata.GetMetadata<NoAuditAttribute>();
        audit.ShouldNotBeNull();
        audit.BodyOnly.ShouldBeTrue();
    }

    [Fact]
    public async Task Private_content_requires_finalize_and_replay_cannot_replace_the_first_bytes()
    {
        var ct = TestContext.Current.CancellationToken;
        var upload = await ReserveAsync(local.Owner, PersonalOwner, ct);
        await AssertPendingAsync(upload, ct);
        (await SendAsync(local.Owner, Put(upload), ct)).ShouldBe(HttpStatusCode.NoContent);
        var replay = Put(upload, new ByteArrayContent(new byte[Payload.Length]));
        await AssertRejectedAsync(local.Owner, replay, upload, HttpStatusCode.PreconditionFailed, ct);

        using var response = await local.Owner.PostAsync($"{Files}/{upload.FileAssetId}/finalize", null, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var asset = await response.TryDeserializeAsync<FileAssetDto>(ct);
        asset.ShouldNotBeNull();
        (asset.Id == upload.FileAssetId).ShouldBeTrue();
        asset.Status.ShouldBe(FileAssetStatus.Available);
        asset.Visibility.ShouldBe(Visibility.Private);
        (asset.PublicUrl is null).ShouldBeTrue();
        string path = $"{Files}/{upload.FileAssetId}/content";
        using var denied = await local.Anonymous.GetAsync(path, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var content = await local.Owner.GetAsync(path, ct);
        content.StatusCode.ShouldBe(HttpStatusCode.OK);
        byte[] actual = await content.Content.ReadAsByteArrayAsync(ct);
        actual.AsSpan().SequenceEqual(Payload).ShouldBeTrue();
    }

    [Theory]
    [InlineData(-1, MediaType, HttpStatusCode.BadRequest)]
    [InlineData(1, MediaType, HttpStatusCode.BadRequest)]
    [InlineData(0, "text/csv", HttpStatusCode.UnsupportedMediaType)]
    public async Task Mismatched_entity_headers_fail_before_any_bytes_are_stored(
        int lengthDelta, string mediaType, HttpStatusCode expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var upload = await ReserveAsync(local.Owner, PersonalOwner, ct);
        byte[] bytes = [.. Payload];
        Array.Resize(ref bytes, bytes.Length + lengthDelta);
        var body = new ByteArrayContent(bytes);
        var request = Put(upload, body);
        body.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        await AssertRejectedAsync(local.Owner, request, upload, expected, ct);
        (await SendAsync(local.Owner, Put(upload), ct)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*")]
    [InlineData("\"unissued\"")]
    public async Task Missing_or_invalid_precondition_leaves_the_issued_grant_usable(string? replacement)
    {
        var ct = TestContext.Current.CancellationToken;
        var upload = await ReserveAsync(local.Owner, PersonalOwner, ct);
        var request = Put(upload);
        request.Headers.Remove(Validator).ShouldBeTrue();
        if (replacement is not null)
        {
            request.Headers.TryAddWithoutValidation(Validator, replacement).ShouldBeTrue();
        }

        await AssertRejectedAsync(local.Owner, request, upload, HttpStatusCode.PreconditionFailed, ct);
        (await SendAsync(local.Owner, Put(upload), ct)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Presenting_a_valid_grant_on_another_pending_asset_redeems_neither_grant()
    {
        var ct = TestContext.Current.CancellationToken;
        var first = await ReserveAsync(local.Owner, PersonalOwner, ct);
        var second = await ReserveAsync(local.Owner, PersonalOwner, ct);
        (first.FileAssetId != second.FileAssetId).ShouldBeTrue();
        (first.RequiredHeaders[Validator] != second.RequiredHeaders[Validator]).ShouldBeTrue();
        var swapped = Put(first);
        swapped.RequestUri = second.UploadUrl;
        await AssertRejectedAsync(local.Owner, swapped, second, HttpStatusCode.PreconditionFailed, ct);
        await AssertPendingAsync(first, ct);
        (await SendAsync(local.Owner, Put(first), ct)).ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(local.Owner, Put(second), ct)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task An_upload_grant_alone_does_not_authenticate_the_caller()
    {
        var ct = TestContext.Current.CancellationToken;
        var upload = await ReserveAsync(local.Owner, PersonalOwner, ct);
        await AssertRejectedAsync(local.Anonymous, Put(upload), upload, HttpStatusCode.Unauthorized, ct);
        (await SendAsync(local.Owner, Put(upload), ct)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Upload_permission_does_not_confer_ownership_and_its_revocation_blocks_the_owner()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = await new OrganizationScenario(factory).CreateUserAsync(local.Owner);
        var token = await new AuthHelper(factory).GetTokenAsync(actor.Email, TestConstants.DefaultPassword, ct: ct);
        using var member = local.CreateClient(token);
        var adminUpload = await ReserveAsync(local.Owner, PersonalOwner, ct);
        var memberUpload = await ReserveAsync(member, PersonalOwner, ct);
        await AssertRejectedAsync(member, Put(adminUpload), adminUpload, HttpStatusCode.NotFound, ct);
        (await SendAsync(local.Owner, Put(adminUpload), ct)).ShouldBe(HttpStatusCode.NoContent);

        await SetBasicRoleAsync(actor.Id, false, ct);
        var before = local.FilesOnDisk();
        (await SendAsync(member, Put(memberUpload), ct)).ShouldBe(HttpStatusCode.Forbidden);
        before.SetEquals(local.FilesOnDisk()).ShouldBeTrue();
        await SetBasicRoleAsync(actor.Id, true, ct);
        (await SendAsync(member, Put(memberUpload), ct)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Withdrawing_attachment_access_during_transfer_discards_the_partial_upload()
    {
        var ct = TestContext.Current.CancellationToken;
        var upload = await ReserveAsync(local.Owner, local.Policy.OwnerType, ct);
        var body = local.Policy.RevokeDuringUpload(Payload, ct);
        body.Headers.ContentLength = Payload.Length;
        var before = local.FilesOnDisk();
        using var request = Put(upload, body);
        using var response = await local.Owner.SendAsync(request, ct);
        // An attachment denial uses the same public error as a missing file.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct);
        problem.GetProperty("code").GetString().ShouldBe("Files.FileNotFound");
        local.Policy.Denied.ShouldBeTrue();
        before.SetEquals(local.FilesOnDisk()).ShouldBeTrue();
        await AssertPendingAsync(upload, ct);
    }

    private async Task SetBasicRoleAsync(Guid actorId, bool enabled, CancellationToken ct)
    {
        string userId = actorId.ToString();
        using var change = await local.Owner.PostAsJsonAsync($"{TestConstants.IdentityBasePath}/users/{userId}/roles",
            new { userId, userRoles = new[] { new { roleName = RoleConstants.Basic, enabled } } }, ct);
        change.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task AssertRejectedAsync(HttpClient client, HttpRequestMessage request, PresignedUploadResponse upload,
        HttpStatusCode expected, CancellationToken ct)
    {
        var before = local.FilesOnDisk();
        (await SendAsync(client, request, ct)).ShouldBe(expected);
        before.SetEquals(local.FilesOnDisk()).ShouldBeTrue();
        await AssertPendingAsync(upload, ct);
    }

    private async Task AssertPendingAsync(PresignedUploadResponse upload, CancellationToken ct)
    {
        using var response = await local.Owner.GetAsync($"{Files}/{upload.FileAssetId}/content", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<PresignedUploadResponse> ReserveAsync(HttpClient client, string ownerType, CancellationToken ct)
    {
        Guid? ownerId = ownerType == PersonalOwner ? null : Guid.NewGuid();
        var command = new RequestUploadUrlCommand(ownerType, ownerId, "contract.txt", MediaType,
            Payload.Length, Visibility.Private, "Document");
        using var response = await client.PostAsJsonAsync($"{Files}/upload-url", command, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var upload = await response.TryDeserializeAsync<PresignedUploadResponse>(ct);
        upload.ShouldNotBeNull();
        (upload.FileAssetId != Guid.Empty).ShouldBeTrue();
        upload.RequiresAuthorization.ShouldBeTrue();
        upload.UploadUrl.IsAbsoluteUri.ShouldBeFalse();
        upload.UploadUrl.OriginalString.StartsWith(Files + "/", StringComparison.Ordinal).ShouldBeTrue();
        upload.UploadUrl.OriginalString.Contains('?').ShouldBeFalse();
        (upload.RequiredHeaders["Content-Type"] == MediaType).ShouldBeTrue();
        string value = upload.RequiredHeaders[Validator];
        (value.Length > 2 && value[0] == '"' && value[^1] == '"').ShouldBeTrue();
        return upload;
    }

    private static HttpRequestMessage Put(PresignedUploadResponse upload, HttpContent? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, upload.UploadUrl)
        {
            Content = body ?? new ByteArrayContent(Payload)
        };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(upload.RequiredHeaders["Content-Type"]);
        request.Headers.TryAddWithoutValidation(Validator, upload.RequiredHeaders[Validator]).ShouldBeTrue();
        return request;
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpRequestMessage request, CancellationToken ct)
    {
        using (request)
        using (var response = await client.SendAsync(request, ct))
        {
            return response.StatusCode;
        }
    }
}
