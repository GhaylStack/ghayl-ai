using System.Text.Json;
using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using GhaylAI.Framework.Shared.Constants;
using GhaylAI.Framework.Shared.Multitenancy;
using GhaylAI.Modules.Identity.Contracts.Services;
using GhaylAI.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using ClosedXML.Excel;
using GhaylAI.Modules.Billing.Contracts;
using GhaylAI.Modules.Billing.Data;
using GhaylAI.Modules.Billing.Domain;
using GhaylAI.Modules.Identity.Contracts.Authorization;
using GhaylAI.Modules.Organizations.Contracts.Authorization;
using GhaylAI.Modules.Reporting.Contracts;
using Integration.Tests.Infrastructure;

namespace Integration.Tests.Tests.Reporting;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class ReportAccessTests(GhaylWebApplicationFactory factory)
{
    private const string Base = "/api/v1/reports";
    private readonly AuthHelper _auth = new(factory);
    private readonly OrganizationScenario _org = new(factory);

    [Theory]
    [InlineData("en-US")]
    [InlineData("ar-OM")]
    [InlineData("pt-BR")]
    public async Task Catalog_discovers_three_localized_authorized_providers(string culture)
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        admin.DefaultRequestHeaders.AcceptLanguage.ParseAdd(culture);
        var rows = await admin.GetFromJsonAsync<List<ReportDefinition>>(Base);
        rows!.Select(r => r.Id).Order().ShouldBe(new[] { "billing", "directory", "tickets" });
        foreach (var row in rows!)
        {
            row.Formats.ShouldContain("xlsx");
            row.Name.ShouldNotBe(row.Id);
            row.Description.ShouldNotBeNullOrWhiteSpace();
            row.Columns.ShouldNotBeEmpty();
            row.Permissions.ShouldNotBeEmpty();
        }
    }

    [Theory]
    [InlineData("directory","preview")]
    [InlineData("billing","export/csv")]
    [InlineData("tickets","preview")]
    public async Task Report_permission_does_not_grant_source_access(string id,string action)
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var actor = await _org.CreateUserAsync(admin, ReportPermissions.View, ReportPermissions.Export);
        // Registration grants Basic, which includes ticket and billing reads. This fixture has only reporting rights.
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenant = await services.GetRequiredService<IMultiTenantStore<AppTenantInfo>>().GetAsync("root");
        services.GetRequiredService<IMultiTenantContextSetter>().MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenant);
        var users = services.GetRequiredService<UserManager<GhaylUser>>();
        var registered = await users.FindByIdAsync(actor.Id.ToString());
        (await users.RemoveFromRoleAsync(registered!,RoleConstants.Basic)).Succeeded.ShouldBeTrue();
        await services.GetRequiredService<IUserPermissionService>().InvalidatePermissionCacheAsync(actor.Id.ToString(),CancellationToken.None);
        using var user = await _auth.CreateAuthenticatedClientAsync(actor.Email, TestConstants.DefaultPassword);
        using var response = await user.PostAsJsonAsync($"{Base}/{id}/{action}", new { });
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync()).ShouldNotContain("totalCount");
    }

    [Fact]
    public async Task Directory_checks_inherited_scope_again_after_move_and_role_revocation()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var viewer = await _org.CreateUserAsync(admin, ReportPermissions.View, ReportPermissions.Export,
            IdentityPermissions.Users.View, OrganizationsPermissions.ManageMembers);
        var member = await _org.CreateUserAsync(admin);
        var type = await OrganizationScenario.TypeAsync(admin);
        var parent = await OrganizationScenario.UnitAsync(admin,type);
        var destination = await OrganizationScenario.UnitAsync(admin,type);
        var child = await OrganizationScenario.UnitAsync(admin,type,parent);
        var start = DateTimeOffset.UtcNow.AddHours(-1);
        await OrganizationScenario.PostIdAsync(admin,$"units/{parent}/grants",new { id=parent,userId=viewer.Id,
            permission=OrganizationsPermissions.ManageMembers, validFromUtc=start, includeDescendants=true });
        await OrganizationScenario.PostIdAsync(admin,$"units/{child}/memberships",new { id=child,userId=member.Id,
            validFromUtc=start, isPrimary=false });
        using var user = await _auth.CreateAuthenticatedClientAsync(viewer.Email,TestConstants.DefaultPassword);
        var filter = new { unitId=child };
        using var preview = await user.PostAsJsonAsync(Base+"/directory/preview",filter);
        preview.EnsureSuccessStatusCode();
        (await preview.Content.ReadAsStringAsync()).ShouldContain(member.Email);
        using var initial = await user.PostAsJsonAsync(Base+"/directory/export/csv",filter);
        initial.EnsureSuccessStatusCode();
        (await initial.Content.ReadAsStringAsync()).ShouldContain(member.Email);
        using var moved = await OrganizationScenario.MoveAsync(admin,child,destination);
        moved.EnsureSuccessStatusCode();
        using var hidden = await user.PostAsJsonAsync(Base+"/directory/export/csv",filter);
        hidden.EnsureSuccessStatusCode();
        (await hidden.Content.ReadAsStringAsync()).ShouldNotContain(member.Email);
        using var after = await user.PostAsJsonAsync(Base+"/directory/preview",filter);
        (await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalCount").GetInt64().ShouldBe(0);
        await _org.RemoveTestRoleAsync(viewer.Id);
        using var denied = await user.PostAsJsonAsync(Base+"/directory/export/csv",filter);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("tenant","elsewhere")]
    [InlineData("status","unknown")]
    [InlineData("to","9999-12-31")]
    [InlineData("unitId","00000000-0000-0000-0000-000000000001")]
    public async Task Billing_rejects_undeclared_or_invalid_filters(string key,string value)
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        using var response = await admin.PostAsJsonAsync(Base+"/billing/preview", new Dictionary<string,string>{{key,value}});
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Global_invoice_store_is_filtered_before_paging_totals_and_export()
    {
        string suffix = Guid.NewGuid().ToString("N")[..8];
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var own = Invoice.CreateDraft("root","R-"+suffix,2097,9,"USD");
        var other = Invoice.CreateDraft("outside-"+suffix,"F-"+suffix,2097,9,"USD");
        own.AddLineItem(InvoiceLineItemKind.BaseFee,"test",2,12.5m);
        other.AddLineItem(InvoiceLineItemKind.BaseFee,"test",3,99m);
        db.Invoices.AddRange(own,other);
        await db.SaveChangesAsync();
        try
        {
            using var admin = await _auth.CreateRootAdminClientAsync();
            var filter = new { from="2097-09-01", to="2097-09-30" };
            using var preview = await admin.PostAsJsonAsync(Base+"/billing/preview",filter);
            preview.EnsureSuccessStatusCode();
            var result = await preview.Content.ReadFromJsonAsync<JsonElement>();
            result.GetProperty("totalCount").GetInt64().ShouldBe(1);
            result.GetProperty("totals")[0].GetProperty("value").GetDecimal().ShouldBe(25m);
            using var csv = await admin.PostAsJsonAsync(Base+"/billing/export/csv",filter);
            csv.EnsureSuccessStatusCode();
            string contents = await csv.Content.ReadAsStringAsync();
            contents.ShouldContain(own.InvoiceNumber);
            contents.ShouldNotContain(other.InvoiceNumber);
            using var xlsx = await admin.PostAsJsonAsync(Base+"/billing/export/xlsx",filter);
            xlsx.EnsureSuccessStatusCode();
            using var stream = await xlsx.Content.ReadAsStreamAsync();
            using var workbook = new XLWorkbook(stream);
            workbook.Worksheet(1).Cell(2,5).GetValue<decimal>().ShouldBe(25);
        }
        finally
        {
            db.Invoices.RemoveRange(own,other);
            await db.SaveChangesAsync();
        }
    }
}
