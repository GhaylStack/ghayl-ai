using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Identity.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GhaylAI.Modules.Identity.Services;

public sealed record MobileSessionRequest(string RefreshToken, string? ExpoToken = null);

internal static class MobileSessions
{
    internal static void MapMobileSessions(this RouteGroupBuilder group)
    {
        group.MapPut("/mobile-device", async (MobileSessionRequest request, IdentityDbContext db, ICurrentUser actor,
            IDataProtectionProvider protection, IConfiguration config, CancellationToken ct) =>
        {
            if (!string.Equals(config["MobilePush:Provider"], "Expo", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            if (request.ExpoToken is not { Length: > 15 and < 256 } token ||
                !System.Text.RegularExpressions.Regex.IsMatch(token, @"\A(?:Expo|Exponent)PushToken\[[a-zA-Z0-9_-]+\]\z",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) return Results.BadRequest();
            var fingerprint = Fingerprint(request.RefreshToken);
            if (fingerprint is null) return Results.BadRequest();
            string userId = actor.GetUserId().ToString();
            string encrypted = protection.CreateProtector("Mobile.Device.v1").Protect(token);
            var now = DateTime.UtcNow;
            int changed = await db.UserSessions.Where(s => s.UserId == userId && !s.IsRevoked && s.ExpiresAt > now &&
                s.RefreshTokenHash == fingerprint).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProtectedDeviceToken, encrypted), ct).ConfigureAwait(false);
            return changed == 1 ? Results.NoContent() : Results.Unauthorized();
        }).RequireAuthorization().RequireRateLimiting("auth").WithName("BindMobileDevice");

        group.MapPost("/mobile-session/logout", async (MobileSessionRequest request, ISessionService sessions, ICurrentUser actor, CancellationToken ct) =>
        {
            string? fingerprint = Fingerprint(request.RefreshToken);
            if (fingerprint is null) return Results.BadRequest();
            Guid? id = await sessions.GetSessionIdByRefreshTokenAsync(fingerprint, ct).ConfigureAwait(false);
            if (id.HasValue) await sessions.RevokeSessionAsync(id.Value, actor.GetUserId().ToString(), cancellationToken: ct).ConfigureAwait(false);
            return Results.NoContent();
        }).RequireAuthorization().WithName("EndMobileSession");
    }

    private static string? Fingerprint(string? refreshToken) =>
        refreshToken is { Length: > 0 and <= 4096 }
            ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)).AsSpan(0, 8))
            : null;
}

internal sealed class MobileNotificationDelivery(IdentityDbContext db, IDataProtectionProvider protection, IConfiguration config,
    IMultiTenantContextAccessor<AppTenantInfo> tenants, IHttpClientFactory clients, ILogger<MobileNotificationDelivery> logger) : IMobileNotificationDelivery
{
    public async Task NotifyAsync(string tenantId, string userId, CancellationToken cancellationToken = default)
    {
        if (tenants.MultiTenantContext.TenantInfo?.Id != tenantId ||
            !string.Equals(config["MobilePush:Provider"], "Expo", StringComparison.OrdinalIgnoreCase)) return;
        var now = DateTime.UtcNow;
        var devices = await db.UserSessions.AsNoTracking().Where(s => s.UserId == userId && !s.IsRevoked &&
            s.ExpiresAt > now && s.ProtectedDeviceToken != null).Select(s => s.ProtectedDeviceToken!).ToListAsync(cancellationToken).ConfigureAwait(false);
        var protector = protection.CreateProtector("Mobile.Device.v1");
        using var client = clients.CreateClient("MobilePush");
        client.Timeout = TimeSpan.FromSeconds(5);
        var sent = new HashSet<string>(StringComparer.Ordinal);
        foreach (string device in devices)
        {
            try
            {
                string token = protector.Unprotect(device);
                if (!sent.Add(token)) continue;
                using var response = await client.PostAsJsonAsync(new UriBuilder(Uri.UriSchemeHttps, "exp.host") { Path = "/--/api/v2/push/send" }.Uri,
                    new { to = token, body = "New notification", sound = "default" }, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) LogFailure(logger);
            }
            catch (Exception ex) when (ex is HttpRequestException or CryptographicException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                LogFailure(logger);
            }
        }
    }

    private static void LogFailure(ILogger logger) =>
        LoggerMessage.Define(LogLevel.Warning, new EventId(241, "MobilePushUnavailable"), "Mobile notification delivery unavailable")(logger, null);
}