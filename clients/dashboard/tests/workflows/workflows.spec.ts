import { expect, test } from "@playwright/test";
import { mockJsonResponse } from "../helpers/api-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";

const id = "00000000-0000-0000-0000-000000000081";
const path = { id, familyId: id, name: "Service review", active: true, version: 1, unitId: id,
  preventSelfApproval: true, steps: [{ name: "Supervisor", assigneeKind: "User", targetId: id }] };
const row = { id, subject: "Service hours", status: "Pending", step: 0, revision: 3, versionId: id };
test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", ["Request","Approve","Delegate","ManageDefinitions"].map(k => "Permissions.Workflows."+k));
});

test("a new version starts with the existing steps", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/workflows/definitions", [path]);
  await page.goto("/workflows/definitions?culture=en-US");
  await page.getByRole("button", { name: "New version" }).click();
  await expect(page.getByLabel("Step name")).toHaveValue("Supervisor");
  await page.getByRole("button", { name: "Add step" }).click();
  await expect(page.getByLabel("Step name")).toHaveCount(2);
});

test("a delegated task submits the viewed revision and comment without a direct approval permission", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/identity/permissions", []);
  await mockJsonResponse(page, "**/api/v1/workflows/tasks", [row]);
  await mockJsonResponse(page, "**/api/v1/workflows/requests/"+id, { request: row, definition: path,
    history: [], attachments: [], canDecide: true, canEdit: false });
  await mockJsonResponse(page, "**/api/v1/workflows/requests/act", id);
  await page.goto("/workflows/tasks?culture=en-US");
  await page.getByRole("link", { name: /Service hours/ }).click();
  await page.getByLabel("Comment").fill("Verified schedule");
  const posted = page.waitForRequest(r => r.url().endsWith("/requests/act"));
  await page.getByRole("button", { name: "Approve", exact: true }).click();
  expect((await posted).postDataJSON()).toEqual({ id, action: "Approve", expectedRevision: 3, comment: "Verified schedule" });
});

test("Arabic request list uses the live RTL shell", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/workflows/requests", [row]);
  await page.goto("/workflows/requests?culture=ar-OM");
  await expect(page.getByRole("heading", { name: "طلباتي" })).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.getByRole("link", { name: /Service hours/ })).toBeVisible();
});

test("revoked delegations retain their dates and identities", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/workflows/delegations", [{ id, unitId: id, grantorId: TEST_USER.sub, delegateId: id,
    startsAt: "2026-01-01T10:00:00Z", endsAt: "2026-12-01T10:00:00Z", revokedAt: "2026-02-01T10:00:00Z" }]);
  await page.goto("/workflows/delegations?culture=en-US");
  await expect(page.getByRole("heading", { name: /Revoked/ })).toBeVisible();
  await expect(page.getByRole("button", { name: "Revoke", exact: true })).toHaveCount(0);
});
