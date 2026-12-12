using Integration.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace Integration.Tests.Tests.Sessions;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class MobileSessionsTests(GhaylWebApplicationFactory factory)
{
    [Fact]
    public async Task DeviceRegistrationAndLogoutRequireTheOwningLiveSession()
    {
        var auth = new AuthHelper(factory);
        using var admin = await auth.CreateRootAdminClientAsync();
        var account = await IdentityUserSeeder.CreateLoginableUserAsync(factory, admin, "mobile");
        var token = await auth.GetTokenAsync(account.Email, account.Password);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        client.DefaultRequestHeaders.Add("tenant", TestConstants.RootTenantId);
        var settings = factory.Services.GetRequiredService<IConfiguration>();
        string? original = settings["MobilePush:Provider"];
        try
        {
            var body = new { token.RefreshToken, ExpoToken = "ExpoPushToken[synthetic_device_fixture]" };
            using var disabled = await client.PutAsJsonAsync("/api/v1/identity/mobile-device", body);
            disabled.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            settings["MobilePush:Provider"] = "Expo";
            using var wrongAccount = await admin.PutAsJsonAsync("/api/v1/identity/mobile-device", body);
            wrongAccount.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var malformed = await client.PutAsJsonAsync("/api/v1/identity/mobile-device", new { token.RefreshToken, ExpoToken = "invalid" });
            malformed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            using var bound = await client.PutAsJsonAsync("/api/v1/identity/mobile-device", body);
            bound.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            using var logout = await client.PostAsJsonAsync("/api/v1/identity/mobile-session/logout", new { token.RefreshToken });
            logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            using var stale = await client.PutAsJsonAsync("/api/v1/identity/mobile-device", body);
            stale.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var refresh = await client.PostAsJsonAsync("/api/v1/identity/token/refresh", new { token.RefreshToken });
            refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
        finally
        {
            settings["MobilePush:Provider"] = original;
        }
    }
}