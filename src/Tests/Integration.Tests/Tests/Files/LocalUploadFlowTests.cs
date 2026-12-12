using System.Text;
using GhaylAI.Framework.Storage;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Integration.Tests.Tests.Files;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class LocalUploadFlowTests(GhaylWebApplicationFactory factory)
{
    private const string Files = "/api/v1/files";

    [Fact]
    public async Task Local_public_upload_is_private_until_finalize_and_cannot_be_uploaded_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var webRoot = Directory.CreateTempSubdirectory("ghayl-local-upload-");
        try
        {
            using var app = factory.WithWebHostBuilder(builder =>
            {
                builder.UseWebRoot(webRoot.FullName);
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IStorageService>();
                    services.AddHeroLocalFileStorage();
                });
            });
            var token = await new AuthHelper(factory).GetRootAdminTokenAsync(ct);
            using var client = app.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            client.DefaultRequestHeaders.Add("tenant", TestConstants.RootTenantId);
            byte[] bytes = Encoding.UTF8.GetBytes("Local synthetic fixture");

            using var reservation = await client.PostAsJsonAsync($"{Files}/upload-url", new
            {
                ownerType = "MyFiles",
                fileName = "local.txt",
                contentType = "text/plain",
                sizeBytes = bytes.Length,
                visibility = 0,
                category = "Document",
            }, ct);
            reservation.StatusCode.ShouldBe(HttpStatusCode.OK);
            var upload = await reservation.DeserializeAsync<PresignedUploadResponse>();
            upload.RequiresAuthorization.ShouldBeTrue();
            upload.UploadUrl.IsAbsoluteUri.ShouldBeFalse();

            using (var first = await PutAsync(client, upload, bytes, ct))
                first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            using (var replay = await PutAsync(client, upload, bytes, ct))
                replay.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
            using (var pending = await client.GetAsync($"{Files}/{upload.FileAssetId}/content", ct))
                pending.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            Directory.EnumerateFiles(webRoot.FullName, "local.txt", SearchOption.AllDirectories).Single()
                .ShouldStartWith(Path.Combine(webRoot.FullName, "private", "pending-public"));

            using var finalized = await client.PostAsync($"{Files}/{upload.FileAssetId}/finalize", null, ct);
            finalized.StatusCode.ShouldBe(HttpStatusCode.OK);
            var asset = await finalized.DeserializeAsync<FileAssetDto>();
            asset.Status.ShouldBe(FileAssetStatus.Available);
            asset.PublicUrl.ShouldNotBeNull();
            asset.PublicUrl.ShouldStartWith("/public/");
            (await client.GetByteArrayAsync(asset.PublicUrl, ct)).ShouldBe(bytes);
        }
        finally
        {
            webRoot.Delete(recursive: true);
        }
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, PresignedUploadResponse upload,
        byte[] bytes, CancellationToken ct)
    {
        using var put = new HttpRequestMessage(HttpMethod.Put, upload.UploadUrl);
        put.Headers.TryAddWithoutValidation("If-Match", upload.RequiredHeaders["If-Match"]);
        put.Content = new ByteArrayContent(bytes);
        put.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(upload.RequiredHeaders["Content-Type"]);
        return await client.SendAsync(put, ct);
    }
}
