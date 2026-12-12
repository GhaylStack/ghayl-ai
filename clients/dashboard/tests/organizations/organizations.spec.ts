import { expect, test } from "@playwright/test";
import { mockJsonResponse } from "../helpers/api-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";
import { THEME } from "../helpers/tenant-theme";

const id = "00000000-0000-0000-0000-000000000041";
const unit = { id, parentId: null, typeId: "team", name: "Service delivery", arabicName: "تقديم الخدمات",
  code: "OPS", isActive: true, sortOrder: 1, description: null };

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
});

test("direct routes require a functional permission before loading organization records", async ({ page }) => {
  let requests = 0;
  await page.route("**/api/v1/organizations/**", route => { requests++; return route.fulfill({ json: [] }); });
  await page.goto(`/organizations/units/${id}?culture=en-US`);
  await expect(page.getByText("You do not have access to this page.")).toBeVisible();
  expect(requests).toBe(0);
});

test("an authorized editor submits the unit type and bilingual names", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/identity/permissions", ["Permissions.Organizations.View", "Permissions.Organizations.ManageHierarchy"]);
  await mockJsonResponse(page, "**/api/v1/organizations/capabilities**", { manageRoots: true });
  await mockJsonResponse(page, "**/api/v1/organizations/types", [{ id: "team", name: "Team" }]);
  await mockJsonResponse(page, "**/api/v1/organizations/units/tree", []);
  await page.route("**/api/v1/organizations/units", route => route.fulfill({ json: id }));
  await page.goto("/organizations?culture=en-US");
  await page.getByRole("button", { name: "Add unit", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("textbox", { name: /^Name/ }).fill("Service delivery");
  await dialog.getByLabel("Arabic name").fill("تقديم الخدمات");
  await dialog.getByLabel("Code").fill("OPS");
  const pending = page.waitForRequest(r => r.method() === "POST" && r.url().endsWith("/organizations/units"));
  await dialog.getByRole("button", { name: "Save" }).click();
  expect((await pending).postDataJSON()).toMatchObject({ typeId: "team", name: "Service delivery", arabicName: "تقديم الخدمات", code: "OPS", parentId: null });
  await expect(dialog).toHaveCount(0);
});

for (const arabic of [false, true]) {
  test(`tenant palette and scoped navigation in ${arabic ? "Arabic RTL" : "English LTR"}`, async ({ page }) => {
    await mockJsonResponse(page, "**/api/v1/identity/permissions", ["Permissions.Organizations.View", "Permissions.Tenants.ViewTheme"]);
    await mockJsonResponse(page, "**/api/v1/tenants/theme", { ...THEME, isDefault: false,
      lightPalette: { ...THEME.lightPalette, primary: "#456754" }, darkPalette: { ...THEME.darkPalette, primary: "#456754" } });
    await mockJsonResponse(page, "**/api/v1/organizations/types", [{ id: "team", name: "Team", arabicName: "فريق" }]);
    await mockJsonResponse(page, "**/api/v1/organizations/capabilities**", { manageRoots: false, manageMembers: false,
      manageHierarchy: false, manageGrants: false });
    await mockJsonResponse(page, "**/api/v1/organizations/units/tree", [unit]);
    await mockJsonResponse(page, `**/api/v1/organizations/units/${id}`, unit);
    await page.goto("/organizations?culture=" + (arabic ? "ar-OM" : "en-US"));
    await expect(page.locator("html")).toHaveAttribute("dir", arabic ? "rtl" : "ltr");
    await expect.poll(() => page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue("--primary").trim())).toBe("#456754");
    await page.getByRole("link", { name: arabic ? unit.arabicName : unit.name, exact: true }).click();
    await expect(page.getByRole("heading", { name: arabic ? unit.arabicName : unit.name })).toBeVisible();
    await expect(page.getByRole("link", { name: arabic ? "الصلاحيات المقيّدة" : "Scoped permissions" })).toHaveCount(0);
    await expect(page.getByRole("button", { name: arabic ? "تعديل" : "Edit", exact: true })).toHaveCount(0);
  });
}
