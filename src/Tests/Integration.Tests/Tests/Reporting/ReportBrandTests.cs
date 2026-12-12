using GhaylAI.Modules.Multitenancy.Contracts.Dtos;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;

namespace Integration.Tests.Tests.Reporting;

[Collection(GhaylCollectionDefinition.Name)]
public sealed class ReportBrandTests(GhaylWebApplicationFactory factory)
{
    private static async Task UploadAsync(HttpClient client, byte[] png)
    {
        string path=TestConstants.TenantsBasePath+"/theme";
        var theme=(await client.GetFromJsonAsync<TenantThemeDto>(path))!;
        using var update=await client.PutAsJsonAsync(path,theme with
        {
            BrandAssets=theme.BrandAssets with {Logo=new(){FileName="mark.png",ContentType="image/png",Data=[..png]}}
        });
        update.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Simultaneous_exports_use_each_tenants_private_storage_brand_and_directory()
    {
        var auth=new AuthHelper(factory);
        using var root=await auth.CreateRootAdminClientAsync();
        var tenants=new List<(string Name,HttpClient Client,byte[] Logo)>();
        try
        {
            foreach(byte shade in new byte[]{1,2})
            {
                string tenant="report"+Guid.NewGuid().ToString("N")[..8];
                string email=tenant+"@example.com";
                using var created=await root.PostAsJsonAsync(TestConstants.TenantsBasePath,new {id=tenant,name=tenant,adminEmail=email,
                    adminPassword=TestConstants.DefaultPassword,issuer=tenant});
                created.EnsureSuccessStatusCode();
                await TenantProvisioningWait.WaitForProvisioningAsync(root,tenant);
                var client=await auth.CreateAuthenticatedClientAsync(email,TestConstants.DefaultPassword,tenant);
                byte[] logo=[..Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aHfgAAAAASUVORK5CYII="),shade];
                tenants.Add((tenant,client,logo));
                await UploadAsync(client,logo);
            }
            var html=await Task.WhenAll(tenants.Select(async tenant=>{
                using var response=await tenant.Client.PostAsJsonAsync("/api/v1/reports/directory/export/print",new {});
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }));
            for(int i=0;i<tenants.Count;i++)
            {
                html[i].ShouldContain(Convert.ToBase64String(tenants[i].Logo));
                html[i].ShouldContain(tenants[i].Name+"@example.com");
                html[i].ShouldNotContain(Convert.ToBase64String(tenants[1-i].Logo));
                html[i].ShouldNotContain(tenants[1-i].Name);
            }
        }
        finally
        {
            foreach(var tenant in tenants) tenant.Client.Dispose();
        }
    }
}
