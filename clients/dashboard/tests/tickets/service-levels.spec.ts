import { expect, test } from "@playwright/test";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks, paged } from "../helpers/shell-mocks";
import { mockJsonResponse } from "../helpers/api-mocks";

const id = "00000000-0000-0000-0000-000000000941";
const ticket = { id, title: "Synthetic service request", number: "TK-42", priority: "Medium", status: "Open",
  reporterUserId: TEST_USER.sub, createdAtUtc: "2026-06-01T09:00:00Z", commentCount: 0 };

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/tickets?**", paged([ticket]));
  await mockJsonResponse(page, "**/api/v1/tickets/*/comments", []);
});

test("sends the overdue filter and displays API counts for the visible scope", async ({ page }) => {
  await mockJsonResponse(page, "**/tickets/sla/metrics", { covered: 13, uncovered: 2, responsesMet: 9,
    responsesBreached: 3, resolutionsMet: 8, resolutionsBreached: 2, escalated: 4, awaitingRecipient: 1, asOfUtc: ticket.createdAtUtc });
  await page.goto("/tickets?culture=en-US");
  const request = page.waitForRequest(r => new URL(r.url()).searchParams.get("overdueOnly") === "true");
  await page.getByRole("checkbox", { name: "Breached deadlines" }).check();
  await request;
  await page.getByRole("button", { name: "Service level indicators" }).click();
  await expect(page.locator("dl").getByText("13", { exact: true })).toBeVisible();
  await expect(page.getByText(/counts include visible, undeleted tickets/i)).toBeVisible();
});

test("shows the absence of a policy on a legacy ticket", async ({ page }) => {
  await mockJsonResponse(page, "**/tickets/" + id, ticket);
  await page.goto("/tickets/" + id + "?culture=en-US");
  await expect(page.getByText("No SLA policy applies to this ticket.")).toBeVisible();
});

test("renders a breached target and escalation history in Arabic and dark mode", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("GhaylAI.theme", "dark"));
  await mockJsonResponse(page, "**/tickets/" + id, { ...ticket, category: "SUPPORT", sla: { version: 2, targets: [{
    kind: "FirstResponse", status: "Breached", dueAtUtc: ticket.createdAtUtc, escalation: "Escalated" }] } });
  await mockJsonResponse(page, "**/tickets/*/sla/history", [{ action: "Escalated", target: "FirstResponse", atUtc: ticket.createdAtUtc, recipientId: TEST_USER.sub }]);
  await page.goto("/tickets/" + id + "?culture=ar-OM");
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.getByRole("heading", { name: /أول استجابة.*تم تجاوز المهلة/ })).toBeVisible();
  await expect(page.locator("ol").getByText(TEST_USER.sub)).toBeVisible();
});

test("policy managers can inspect previous versions and revise the current policy", async ({ page }) => {
  await mockJsonResponse(page, "**/identity/permissions", ["Permissions.Tickets.View", "Permissions.Tickets.ManageSla"]);
  const current = { id, category: "SUPPORT", name: "Support target", priority: "Medium", version: 2, current: true,
    active: true, firstResponseMinutes: 30, resolutionMinutes: 120, unitId: id, escalate: true, changedAtUtc: ticket.createdAtUtc };
  await mockJsonResponse(page, "**/tickets/sla/policies", [current, { ...current, id: "old", version: 1, current: false }]);
  await mockJsonResponse(page, "**/tickets/sla/units", [{ id, name: "Support" }]);
  await page.goto("/tickets?culture=en-US");
  await page.getByRole("button", { name: "Service level policies" }).click();
  await expect(page.getByText(/Support target.*Version 1/)).toBeVisible();
  const revise = page.getByRole("button", { name: "Revise policy" });
  await expect(revise).toHaveCount(1);
  await revise.click();
  await expect(page.getByLabel("Category")).toHaveAttribute("readonly", "");
  await page.getByLabel("First response (minutes)").fill("35");
  const save = page.waitForRequest(r => r.method() === "POST" && r.url().endsWith("/tickets/sla/policies"));
  await page.getByRole("button", { name: "Save version" }).click();
  expect((await save).postDataJSON()).toMatchObject({ category: "SUPPORT", expectedVersion: 2, firstResponseMinutes: 35 });
});
