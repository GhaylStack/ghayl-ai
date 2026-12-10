using GhaylAI.Modules.Files.Contracts.v1.DTOs;
using GhaylAI.Modules.Workflows.Contracts.v1;
using Integration.Tests.Infrastructure;
using Integration.Tests.Infrastructure.Extensions;
using P = GhaylAI.Modules.Workflows.Contracts.WorkflowPermissions;

namespace Integration.Tests.Tests.Workflows;

public sealed partial class WorkflowTests
{
    [Fact]
    public async Task Role_and_unit_steps_use_current_memberships_and_private_attachments_follow_request_access()
    {
        using var admin = await _auth.CreateRootAdminClientAsync();
        var unit = await NewUnitAsync(admin);
        var (participant, email) = await _scenario.CreateUserAsync(admin, P.Approve, "Permissions.Files.View");
        using var reviewer = await _auth.CreateAuthenticatedClientAsync(email, TestConstants.DefaultPassword);
        var roles = await admin.GetFromJsonAsync<List<GhaylAI.Modules.Identity.Contracts.DTOs.UserRoleDto>>(
            $"{TestConstants.IdentityBasePath}/users/{participant}/roles");
        var role = roles!.Single(r => r.RoleName == $"org-editor-{participant}");
        await ScopeAsync(admin, unit, participant, P.Approve);
        var member = await OrganizationScenario.PostIdAsync(admin, $"units/{unit}/memberships",
            new { id = unit, userId = participant, isPrimary = true, validFromUtc = DateTimeOffset.UtcNow.AddDays(-1) });
        var path = await PostAsync(admin, "definitions", new SaveWorkflowVersionCommand(null, unit, "Two assignments", true,
            [new("Role approval", "Role", Guid.Parse(role.RoleId!)), new("Unit approval", "Unit", unit)]));
        await PostAsync(admin, "definitions/activate", new { id = path });
        var request = await DraftAsync(admin, path);
        async Task<HttpResponseMessage> Presign(int visibility) => await admin.PostAsJsonAsync("/api/v1/files/upload-url",
            new { ownerType = "WorkflowRequest", ownerId = request, fileName = "review.pdf", contentType = "application/pdf",
                sizeBytes = 3, visibility, category = "Document" });
        (await Presign(0)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var signed = await (await Presign(1)).DeserializeAsync<PresignedUploadResponse>();
        using var raw = new HttpClient();
        byte[] bytes = [80, 68, 70];
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        (await raw.PutAsync(signed.UploadUrl, content)).EnsureSuccessStatusCode();
        (await admin.PostAsync($"/api/v1/files/{signed.FileAssetId}/finalize", null)).EnsureSuccessStatusCode();
        await PostAsync(admin, "requests/attachments", new { id = request, fileId = signed.FileAssetId });
        (await DetailsAsync(admin, request)).Attachments.ShouldContain(signed.FileAssetId);
        var url = await admin.GetFromJsonAsync<PresignedDownloadResponse>($"/api/v1/files/{signed.FileAssetId}/url");
        url!.RequiresAuthorization.ShouldBeTrue();
        (await admin.GetByteArrayAsync(url.Url)).ShouldBe(bytes);
        (await ActAsync(admin, request, 1, "Submit")).EnsureSuccessStatusCode();
        (await ActAsync(reviewer, request, 3, "Approve")).EnsureSuccessStatusCode();
        (await admin.PostAsync($"/api/v1/organizations/units/{unit}/memberships/{member}/end", null)).EnsureSuccessStatusCode();
        (await ActAsync(reviewer, request, 4, "Approve")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await OrganizationScenario.PostIdAsync(admin, $"units/{unit}/memberships",
            new { id = unit, userId = participant, isPrimary = true, validFromUtc = DateTimeOffset.UtcNow });
        (await ActAsync(reviewer, request, 4, "Approve")).EnsureSuccessStatusCode();
        (await DetailsAsync(admin, request)).Request.Status.ShouldBe("Approved");
    }
}
