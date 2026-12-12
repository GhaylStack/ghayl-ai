using GhaylAI.Modules.Reporting.Contracts;
using GhaylAI.Modules.Identity.Reporting;
using Asp.Versioning;
using GhaylAI.Framework.Core.Context;
using GhaylAI.Framework.Eventing;
using GhaylAI.Framework.Persistence;
using GhaylAI.Framework.Quota;
using GhaylAI.Framework.Storage;
using GhaylAI.Framework.Storage.Local;
using GhaylAI.Framework.Storage.Services;
using GhaylAI.Framework.Web.Modules;
using GhaylAI.Modules.Identity.Authorization;
using GhaylAI.Modules.Identity.Authorization.Jwt;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Identity.Data;
using GhaylAI.Modules.Identity.Domain;
using GhaylAI.Modules.Identity.Features.v1.Groups.AddUsersToGroup;
using GhaylAI.Modules.Identity.Features.v1.Groups.CreateGroup;
using GhaylAI.Modules.Identity.Features.v1.Groups.DeleteGroup;
using GhaylAI.Modules.Identity.Features.v1.Groups.GetGroupById;
using GhaylAI.Modules.Identity.Features.v1.Groups.GetGroupMembers;
using GhaylAI.Modules.Identity.Features.v1.Groups.GetGroups;
using GhaylAI.Modules.Identity.Features.v1.Groups.RemoveUserFromGroup;
using GhaylAI.Modules.Identity.Features.v1.Groups.UpdateGroup;
using GhaylAI.Modules.Identity.Features.v1.Impersonation.EndImpersonation;
using GhaylAI.Modules.Identity.Features.v1.Impersonation.GetImpersonationGrants;
using GhaylAI.Modules.Identity.Features.v1.Impersonation.RevokeImpersonationGrant;
using GhaylAI.Modules.Identity.Features.v1.Impersonation.StartImpersonation;
using GhaylAI.Modules.Identity.Features.v1.Permissions.GetPermissionCatalog;
using GhaylAI.Modules.Identity.Features.v1.Roles;
using GhaylAI.Modules.Identity.Features.v1.Roles.DeleteRole;
using GhaylAI.Modules.Identity.Features.v1.Roles.GetRoleById;
using GhaylAI.Modules.Identity.Features.v1.Roles.GetRoles;
using GhaylAI.Modules.Identity.Features.v1.Roles.GetRoleWithPermissions;
using GhaylAI.Modules.Identity.Features.v1.Roles.UpdateRolePermissions;
using GhaylAI.Modules.Identity.Features.v1.Roles.UpsertRole;
using GhaylAI.Modules.Identity.Features.v1.Sessions.AdminRevokeAllSessions;
using GhaylAI.Modules.Identity.Features.v1.Sessions.AdminRevokeSession;
using GhaylAI.Modules.Identity.Features.v1.Sessions.GetMySessions;
using GhaylAI.Modules.Identity.Features.v1.Sessions.GetTenantSessions;
using GhaylAI.Modules.Identity.Features.v1.Sessions.GetUserSessions;
using GhaylAI.Modules.Identity.Features.v1.Sessions.RevokeAllSessions;
using GhaylAI.Modules.Identity.Features.v1.Sessions.RevokeSession;
using GhaylAI.Modules.Identity.Features.v1.Tokens.RefreshToken;
using GhaylAI.Modules.Identity.Features.v1.Tokens.TokenGeneration;
using GhaylAI.Modules.Identity.Features.v1.TwoFactor.Disable;
using GhaylAI.Modules.Identity.Features.v1.TwoFactor.Enroll;
using GhaylAI.Modules.Identity.Features.v1.TwoFactor.VerifyEnroll;
using GhaylAI.Modules.Identity.Features.v1.Users.AssignUserRoles;
using GhaylAI.Modules.Identity.Features.v1.Users.ChangePassword;
using GhaylAI.Modules.Identity.Features.v1.Users.AdminConfirmEmail;
using GhaylAI.Modules.Identity.Features.v1.Users.ConfirmEmail;
using GhaylAI.Modules.Identity.Features.v1.Users.ResendConfirmationEmail;
using GhaylAI.Modules.Identity.Features.v1.Users.DeleteUser;
using GhaylAI.Modules.Identity.Features.v1.Users.ForgotPassword;
using GhaylAI.Modules.Identity.Features.v1.Users.GetUserById;
using GhaylAI.Modules.Identity.Features.v1.Users.GetUserGroups;
using GhaylAI.Modules.Identity.Features.v1.Users.GetUserPermissions;
using GhaylAI.Modules.Identity.Features.v1.Users.GetUserProfile;
using GhaylAI.Modules.Identity.Features.v1.Users.GetUserRoles;
using GhaylAI.Modules.Identity.Features.v1.Users.GetUsers;
using GhaylAI.Modules.Identity.Features.v1.Users.RegisterUser;
using GhaylAI.Modules.Identity.Features.v1.Users.ResetPassword;
using GhaylAI.Modules.Identity.Features.v1.Users.SearchUsers;
using GhaylAI.Modules.Identity.Features.v1.Users.SelfRegistration;
using GhaylAI.Modules.Identity.Features.v1.Users.SetProfileImage;
using GhaylAI.Modules.Identity.Features.v1.Users.ToggleUserStatus;
using GhaylAI.Modules.Identity.Features.v1.Users.UpdateUser;
using GhaylAI.Modules.Identity.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace GhaylAI.Modules.Identity;

public class IdentityModule : IModule
{
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddScoped<IReportDataProvider, DirectoryReportProvider>();

        GhaylAI.Framework.Shared.Constants.PermissionConstants.Register(
            GhaylAI.Modules.Identity.Contracts.Authorization.IdentityPermissions.All);

        var services = builder.Services;
        services.Configure<PermissionSyncOptions>(builder.Configuration.GetSection(PermissionSyncOptions.SectionName));
        services.AddScoped<RolePermissionSyncer>();
        services.AddHostedService<RolePermissionSyncHostedService>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, PathAwareAuthorizationHandler>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<ICurrentUserService>());
        services.AddScoped<ICurrentUserInitializer>(sp => sp.GetRequiredService<ICurrentUserService>());
        services.AddScoped<IRequestContextService, RequestContextService>();
        services.AddScoped<IRequestContext>(sp => sp.GetRequiredService<IRequestContextService>());
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IImpersonationGrantService, ImpersonationGrantService>();

        // User services - focused single-responsibility services
        services.AddTransient<IUserRegistrationService, UserRegistrationService>();
        services.AddTransient<IUserProfileService, UserProfileService>();
        services.AddTransient<IUserStatusService, UserStatusService>();
        services.AddTransient<IUserRoleService, UserRoleService>();
        services.AddTransient<IUserPasswordService, UserPasswordService>();
        services.AddTransient<IUserPermissionService, UserPermissionService>();

        // Facade for backward compatibility
        services.AddTransient<IUserService, UserService>();

        services.AddTransient<IRoleService, RoleService>();
        services.AddHeroStorage(builder.Configuration);
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddHeroDbContext<IdentityDbContext>();
        // Eventing itself is bootstrapped by the host (AddEventingCore) — the outbox is framework
        // infrastructure, not Identity's. Handler registration stays per module.
        services.AddIntegrationEventHandlers(typeof(IdentityModule).Assembly);
        builder.Services.AddHealthChecks()
            .AddDbContextCheck<IdentityDbContext>(
                name: "db:identity",
                failureStatus: HealthStatus.Unhealthy);
        services.AddScoped<IDbInitializer, IdentityDbInitializer>();

        // Configure password policy options
        services.Configure<PasswordPolicyOptions>(builder.Configuration.GetSection("PasswordPolicy"));

        // Tenant subscription grace period (shared "Billing" section) — used by the login expiry check.
        services.Configure<TenantGraceOptions>(builder.Configuration.GetSection(TenantGraceOptions.SectionName));

        services.AddOptions<TwoFactorOptions>()
            .BindConfiguration(nameof(TwoFactorOptions))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Register password history service
        services.AddScoped<IPasswordHistoryService, PasswordHistoryService>();

        // Register password expiry service
        services.AddScoped<IPasswordExpiryService, PasswordExpiryService>();

        // Register session service and background cleanup
        services.AddScoped<IMobileNotificationDelivery, MobileNotificationDelivery>();
        services.AddScoped<ISessionService, SessionService>();
        services.AddHostedService<SessionCleanupHostedService>();

        // Register group role service for group-derived permissions
        services.AddScoped<IGroupRoleService, GroupRoleService>();

        // Quota gauge: reports live user count per tenant for the Users quota.
        services.AddScoped<IQuotaGaugeProvider, UserCountQuotaGaugeProvider>();

        services.AddIdentity<GhaylUser, GhaylRole>(options =>
        {
            options.Password.RequiredLength = IdentityModuleConstants.PasswordLength;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireUppercase = true;
            options.User.RequireUniqueEmail = true;

            // Account lockout: 5 consecutive failed logins → 15-minute lockout (applies to new users by default).
            // IdentityService's login flow drives AccessFailedAsync / IsLockedOutAsync.
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
           .AddEntityFrameworkStores<IdentityDbContext>()
           .AddDefaultTokenProviders();

        //metrics
        services.AddSingleton<IdentityMetrics>();

        services.ConfigureJwtAuth();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var apiVersionSet = endpoints.NewApiVersionSet()
            .HasApiVersion(new ApiVersion(1))
            .ReportApiVersions()
            .Build();

        var group = endpoints
            .MapGroup("api/v{version:apiVersion}/identity")
            .WithTags("Identity")
            .WithApiVersionSet(apiVersionSet);

        // tokens
        group.MapMobileSessions();
        group.MapGenerateTokenEndpoint().AllowAnonymous().RequireRateLimiting("auth");
        group.MapRefreshTokenEndpoint().AllowAnonymous().RequireRateLimiting("auth");

        // The outbox is dispatched by the framework's OutboxDispatcherHostedService (on by default), which now claims
        // rows with FOR UPDATE SKIP LOCKED so several instances can drain safely. This module still registers no
        // dispatcher of its own: the outbox is framework infrastructure, not Identity's.

        // roles
        group.MapGetRolesEndpoint();
        group.MapGetRoleByIdEndpoint();
        group.MapDeleteRoleEndpoint();
        group.MapGetRolePermissionsEndpoint();
        group.MapUpdateRolePermissionsEndpoint();
        group.MapCreateOrUpdateRoleEndpoint();

        // permission catalog — every permission registered with the host,
        // filtered to the caller's tenant context (root vs admin set)
        group.MapGetPermissionCatalogEndpoint();

        // users
        group.MapAssignUserRolesEndpoint();
        group.MapChangePasswordEndpoint();
        group.MapAdminConfirmEmailEndpoint();
        group.MapResendConfirmationEmailEndpoint().RequireRateLimiting("auth");
        group.MapConfirmEmailEndpoint().RequireRateLimiting("auth");
        group.MapDeleteUserEndpoint();
        group.MapGetUserByIdEndpoint();
        group.MapGetCurrentUserPermissionsEndpoint();
        group.MapGetMeEndpoint();
        group.MapGetUserRolesEndpoint();
        group.MapGetUsersListEndpoint();
        group.MapSearchUsersEndpoint();
        group.MapRegisterUserEndpoint();
        group.MapForgotPasswordEndpoint().RequireRateLimiting("auth");
        group.MapResetPasswordEndpoint().RequireRateLimiting("auth");
        group.MapSelfRegisterUserEndpoint().RequireRateLimiting("auth");
        group.MapToggleUserStatusEndpoint();
        group.MapUpdateUserEndpoint();
        group.MapSetProfileImageEndpoint();

        // sessions - user endpoints
        group.MapGetMySessionsEndpoint();
        group.MapRevokeSessionEndpoint();
        group.MapRevokeAllSessionsEndpoint();

        // sessions - admin endpoints
        group.MapGetTenantSessionsEndpoint();
        group.MapGetUserSessionsEndpoint();
        group.MapAdminRevokeSessionEndpoint();
        group.MapAdminRevokeAllSessionsEndpoint();

        // groups
        group.MapGetGroupsEndpoint();
        group.MapGetGroupByIdEndpoint();
        group.MapCreateGroupEndpoint();
        group.MapUpdateGroupEndpoint();
        group.MapDeleteGroupEndpoint();
        group.MapGetGroupMembersEndpoint();
        group.MapAddUsersToGroupEndpoint();
        group.MapRemoveUserFromGroupEndpoint();

        // user groups
        group.MapGetUserGroupsEndpoint();

        // impersonation
        group.MapStartImpersonationEndpoint();
        group.MapEndImpersonationEndpoint();
        group.MapGetImpersonationGrantsEndpoint();
        group.MapRevokeImpersonationGrantEndpoint();

        // two-factor authentication (TOTP)
        group.MapEnrollTwoFactorEndpoint();
        group.MapVerifyEnrollTwoFactorEndpoint();
        group.MapDisableTwoFactorEndpoint();
    }
}
