import { test, expect, type Page } from "@playwright/test";
import { installShellMocks, SHELL_PERMISSIONS } from "../helpers/shell-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { mockJsonResponse } from "../helpers/api-mocks";

const collection = { id: "collection-1", name: "Approved policies", description: "", visibility: "private", ownerId: "u-test-1", allowedUserIds: [], canManage: true, documentCount: 1, revision: 1 };
const citation = { number: 1, documentId: "document-1", documentVersion: 2, title: "Retention policy", fileName: "policy.txt", chunkId: "chunk-1", pageNumber: null, section: "Retention", quote: "Retain records for seven years.", score: 1, sourceUrl: "/api/v1/knowledge/documents/document-1?version=2" };
const workflow = { id: "workflow-1", name: "Policy review", revision: 1, updatedOnUtc: "2026-12-05T10:00:00Z", steps: [{ name: "Find policy", task: "retrieve", prompt: "Retention period", collectionId: collection.id, usePreviousDocument: false, language: "en", retrievalMode: "lexical" }] };
const run = { id: "run-1", workflowId: workflow.id, workflowName: workflow.name, workflowRevision: 1, status: "completed", startedOnUtc: "2026-12-05T10:01:00Z", completedOnUtc: "2026-12-05T10:01:10Z", steps: [{ ordinal: 0, name: "Find policy", task: "retrieve", status: "completed", errorCode: null, answer: "", citations: [citation], accessRevoked: false, conversationId: null }] };

const previewStep = { ordinal: 0, task: "retrieve", collectionId: collection.id, usePreviousDocument: false,
  language: "en", retrievalMode: "lexical", dependsOn: [] };
const preview = {
  workflowId: workflow.id, workflowRevision: workflow.revision, isGraph: false, steps: [previewStep],
  previewFingerprint: "a".repeat(64),
};

async function setup(page: Page, admin = false, locale = "en-US") {
  await seedAuthedSession(page, TEST_USER);
  await page.addInitScript(language => { localStorage.setItem("GhaylAI.dashboard.lng", language); localStorage.setItem("GhaylAI.theme", "dark"); }, locale);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", [...SHELL_PERMISSIONS, "Permissions.Knowledge.Read", "Permissions.Knowledge.Manage", "Permissions.Knowledge.Ask", "Permissions.Automation.Read", "Permissions.Automation.Manage", "Permissions.Automation.Execute", ...(admin ? ["Permissions.Automation.Connectors"] : [])]);
  await mockJsonResponse(page, "**/api/v1/knowledge/collections", [collection]);
  await mockJsonResponse(page, "**/api/v1/knowledge/collections/collection-1/documents", [{ id: "document-1", collectionId: collection.id, title: citation.title, fileName: citation.fileName, version: 2 }]);
  await mockJsonResponse(page, "**/api/v1/automation/workflows", [workflow]);
  await mockJsonResponse(page, "**/api/v1/automation/workflows/workflow-1/runs", [run]);
  await mockJsonResponse(page, "**/api/v1/automation/runs/run-1", run);
  await mockJsonResponse(page, "**/api/v1/knowledge/documents/document-1?version=2", { id: "document-1", title: citation.title, version: 2, sections: [{ chunkId: citation.chunkId, text: citation.quote, section: citation.section, ordinal: 0, pageNumber: null }] });
  if (admin) {
    await mockJsonResponse(page, "**/api/v1/automation/sources", [{ id: "approved", label: "Approved local folder" }]);
    await mockJsonResponse(page, "**/api/v1/automation/connectors", []);
  }
}

test("saves explicit ordered steps, runs them, and opens a current authorized source", async ({ page }) => {
  await setup(page);
  let saved: Record<string, unknown> | undefined;
  let workflows: unknown[] = [];
  await page.route("**/api/v1/automation/workflows", route => {
    if (route.request().method() === "POST") {
      saved = route.request().postDataJSON();
      workflows = [{ ...workflow, ...saved }];
      return route.fulfill({ json: workflows[0] });
    }
    return route.fulfill({ json: workflows });
  });
  let executed = false;
  await mockJsonResponse(page, "**/api/v1/automation/workflows/workflow-1/preview", { ...preview, steps: [
    { ...previewStep, retrievalMode: null },
    { ...previewStep, ordinal: 1, task: "summarize", retrievalMode: null, usePreviousDocument: true },
  ] });
  await page.route("**/api/v1/automation/workflows/workflow-1/runs*", route => {
    if (route.request().method() === "POST") {
      executed = true;
      expect(route.request().headers().tenant).toBe("acme");
      expect(route.request().headers()["idempotency-key"]).toMatch(/^a{64}\.[0-9a-f-]{36}$/);
      expect(new URL(route.request().url()).searchParams.get("expectedRevision")).toBe("1");
      return route.fulfill({ json: run });
    }
    return route.fulfill({ json: executed ? [run] : [] });
  });
  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: "New workflow", exact: true }).click();
  await page.getByLabel("Workflow name", { exact: true }).fill("Find and summarize policy");
  await page.getByRole("group", { name: "Step 1", exact: true }).getByLabel("Knowledge collection", { exact: true }).selectOption(collection.id);
  await page.getByRole("group", { name: "Step 1", exact: true }).getByLabel("Instructions for this step").fill("Find the approved retention policy.");
  await page.getByRole("button", { name: "Add step", exact: true }).click();
  const second = page.getByRole("group", { name: "Step 2", exact: true });
  await second.getByLabel("Task", { exact: true }).selectOption("summarize");
  await second.getByLabel("Use the first source from the previous step").check();
  await second.getByLabel("Instructions for this step").fill("Summarize its retention rules.");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Find and summarize policy" })).toBeVisible();
  expect(saved).toMatchObject({ name: "Find and summarize policy", steps: [{ task: "retrieve", prompt: "Find the approved retention policy.", collectionId: collection.id }, { task: "summarize", prompt: "Summarize its retention rules.", collectionId: collection.id, usePreviousDocument: true, documentId: null }] });
  await page.getByRole("button", { name: "Run workflow", exact: true }).click();
  const review = page.getByRole("dialog", { name: "Review this workflow run" });
  await expect(review).toContainText("Revision 1");
  await expect(review).toContainText("Summarize a document");
  await expect(review).toContainText("Use the first source from the previous step");
  expect(executed).toBe(false);
  await review.getByRole("button", { name: "Confirm run" }).click();
  await expect(page.getByRole("region", { name: "Run results" })).toBeVisible();
  expect(executed).toBe(true);
  await page.getByRole("button", { name: /Retention policy/ }).click();
  await expect(page.getByRole("dialog")).toContainText(citation.quote);
});

test("Arabic cancellation and unavailable or changed previews keep history without starting a run", async ({ page }) => {
  await setup(page, false, "ar-OM");
  let response: "current" | "changed" | "denied" = "current";
  let starts = 0;
  await page.route("**/api/v1/automation/workflows/workflow-1/preview", route => {
    if (response === "current") return route.fulfill({ json: preview });
    if (response === "changed") return route.fulfill({ json: { ...preview, workflowRevision: 2 } });
    return route.fulfill({ status: 403, json: {} });
  });
  await page.route("**/api/v1/automation/workflows/workflow-1/runs*", route => {
    if (route.request().method() === "POST") starts++;
    return route.fulfill({ json: [run] });
  });
  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: /Policy review/ }).click();
  await page.locator(".automation-history button").click();
  await expect(page.getByText(citation.quote)).toBeVisible();
  const open = page.getByRole("button", { name: "تشغيل المسار", exact: true });
  const dialog = page.getByRole("dialog", { name: "مراجعة تشغيل المسار" });
  const confirm = dialog.getByRole("button", { name: "تأكيد التشغيل" });
  await open.click();
  await expect(confirm).toBeEnabled();
  await dialog.getByRole("button", { name: "إلغاء" }).click();
  for (const state of ["changed", "denied"] as const) {
    response = state;
    await open.click();
    await expect(dialog.getByRole("alert")).toBeVisible();
    await expect(confirm).toBeDisabled();
    await page.keyboard.press("Escape");
  }
  await expect(page.getByText(citation.quote)).toBeVisible();
  expect(starts).toBe(0);
});

test("a revision conflict preserves the selected run and never resubmits", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/automation/workflows/workflow-1/preview", preview);
  const attempts: string[] = [];
  await page.route("**/api/v1/automation/workflows/workflow-1/runs*", route => {
    if (route.request().method() === "GET") return route.fulfill({ json: [run] });
    attempts.push(new URL(route.request().url()).search);
    return route.fulfill({ status: 409, json: { status: 409 } });
  });
  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: /Policy review/ }).click();
  await page.locator(".automation-history button").click();
  await expect(page.getByText(citation.quote)).toBeVisible();
  await page.getByRole("button", { name: "Run workflow", exact: true }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Confirm run" }).click();
  await expect(page.getByText(/The item changed or is already running/)).toBeVisible();
  await expect(page.getByText(citation.quote)).toBeVisible();
  expect(attempts).toEqual(["?expectedRevision=1"]);
});

test("the run owner can request cancellation from an active history item", async ({ page }) => {
  await setup(page);
  let status = "running";
  let cancellations = 0;
  await page.route("**/api/v1/automation/workflows/workflow-1/runs", route =>
    route.fulfill({ json: [{ ...run, status, completedOnUtc: null, steps: [] }] }));
  await page.route("**/api/v1/automation/runs/run-1", route =>
    route.fulfill({ json: { ...run, status, completedOnUtc: null, steps: [] } }));
  await page.route("**/api/v1/automation/runs/run-1/cancel", route => {
    expect(route.request().method()).toBe("POST");
    cancellations++;
    status = "cancelling";
    return route.fulfill({ status: 202 });
  });

  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: /Policy review/ }).click();
  await page.locator(".automation-history button").click();
  const cancel = page.getByRole("button", { name: "Request cancellation" });
  await cancel.click();
  await expect(page.getByText("The run will stop after any step that has already started.")).toBeVisible();
  await expect(cancel).toHaveCount(0);
  expect(cancellations).toBe(1);
});

test("a manually retried preview keeps its key through reload and pending cancellation", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/automation/workflows/workflow-1/preview", preview);
  const attempts: string[] = [];
  const cancelling = { ...run, status: "cancelling", completedOnUtc: null };
  await page.route("**/api/v1/automation/runs/run-1", route =>
    route.fulfill({ json: attempts.length === 2 ? cancelling : run }));
  await page.route("**/api/v1/automation/workflows/workflow-1/runs*", route => {
    if (route.request().method() === "GET") return route.fulfill({ json: [run] });
    attempts.push(route.request().headers()["idempotency-key"]);
    if (attempts.length === 1) return route.fulfill({ status: 503, json: { status: 503 } });
    return route.fulfill({ json: attempts.length === 2 ? cancelling : run });
  });
  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: /Policy review/ }).click();
  const runButton = page.getByRole("button", { name: "Run workflow", exact: true });
  const confirm = async () => {
    await runButton.click();
    await page.getByRole("dialog").getByRole("button", { name: "Confirm run" }).click();
  };
  await confirm();
  await expect(page.getByRole("alert")).toBeVisible();
  expect(attempts).toHaveLength(1);
  await page.reload();
  await page.getByRole("button", { name: /Policy review/ }).click();
  expect(attempts).toHaveLength(1);
  await confirm();
  const cancellationHint = page.getByText("The run will stop after any step that has already started.");
  await expect(cancellationHint).toBeVisible();
  expect(attempts).toHaveLength(2);
  expect(attempts[1]).toBe(attempts[0]);
  await confirm();
  await expect(cancellationHint).toHaveCount(0);
  expect(attempts).toHaveLength(3);
  expect(attempts[2]).toBe(attempts[0]);
  await confirm();
  await expect.poll(() => attempts.length).toBe(4);
  expect(attempts[3]).not.toBe(attempts[0]);
});

for (const [locale, review, revision, hint] of [
  ["en-US", "Review needed", "Revision 1", "Before starting another run"],
  ["ar-OM", "مراجعة مطلوبة", "المراجعة 1", "قبل بدء تشغيل جديد"],
] as const) {
  test(`run history flags uncertain results without replaying work in ${locale}`, async ({ page }) => {
    await setup(page, false, locale);
    const nodeId = "c3177d17-61a6-4f29-a9eb-cb83a41f25e8";
    const pending = { ...run, status: "failed", requiresReconciliation: true,
      steps: [{ ...run.steps[0], task: "answer", status: "failed", citations: [], nodeId, requiresReconciliation: true }] };
    await mockJsonResponse(page, "**/api/v1/automation/workflows", [{ ...workflow, revision: 2 }]);
    await mockJsonResponse(page, "**/api/v1/automation/runs/run-1", pending);
    let starts = 0;
    await page.route("**/api/v1/automation/workflows/workflow-1/runs*", route => {
      if (route.request().method() === "POST") starts++;
      return route.fulfill({ json: [{ ...pending, steps: [] }] });
    });
    await page.goto("/knowledge/automation");
    await page.getByRole("button", { name: /Policy review/ }).click();
    await page.getByRole("button").filter({ hasText: review }).click();
    const results = page.locator(".automation-results");
    await expect(results.getByRole("status")).toContainText(hint);
    await expect(results.getByText(revision, { exact: true })).toBeVisible();
    await expect(results.getByRole("article")).toContainText(review);
    await expect(results.getByText(nodeId)).toHaveAttribute("dir", "ltr");
    expect(starts).toBe(0);
  });
}

test("saves graph dependencies and a conditional branch", async ({ page }) => {
  await setup(page);
  let saved: { steps: Record<string, unknown>[] } | undefined;
  let workflows: unknown[] = [];
  await page.route("**/api/v1/automation/workflows", route => {
    if (route.request().method() === "POST") {
      const value = route.request().postDataJSON();
      saved = value;
      workflows = [{ ...workflow, ...value }];
      return route.fulfill({ json: workflows[0] });
    }
    return route.fulfill({ json: workflows });
  });

  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: "New workflow", exact: true }).click();
  await page.getByLabel("Workflow name", { exact: true }).fill("Fallback policy");
  const first = page.getByRole("group", { name: "Step 1", exact: true });
  await first.getByLabel("Step name").fill("Primary lookup");
  await first.getByLabel("Knowledge collection", { exact: true }).selectOption(collection.id);
  await first.getByLabel("Instructions for this step").fill("Find the primary policy.");
  await page.getByRole("button", { name: "Edit step dependencies" }).click();
  await page.getByRole("button", { name: "Add step", exact: true }).click();
  const second = page.getByRole("group", { name: "Step 2", exact: true });
  await second.getByLabel("Knowledge collection", { exact: true }).selectOption(collection.id);
  await second.getByLabel("Instructions for this step").fill("Find the fallback policy.");
  await second.getByLabel("Primary lookup", { exact: true }).check();
  await second.getByLabel("Run based on").selectOption({ label: "Primary lookup" });
  await second.getByLabel("Required outcome").selectOption("refused");
  await page.getByRole("button", { name: "Save", exact: true }).click();

  await expect(page.getByText("Depends on Primary lookup")).toBeVisible();
  const root = saved?.steps[0]?.nodeId;
  expect(root).toEqual(expect.any(String));
  expect(saved?.steps[1]).toMatchObject({ nodeId: expect.any(String), dependsOn: [root],
    when: { nodeId: root, outcome: "refused" }, usePreviousDocument: false });
});

test("revoked history hides copied answer and source content", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/automation/runs/run-1", { ...run, steps: [{ ...run.steps[0], accessRevoked: true, answer: "MUST NOT BE DISPLAYED", citations: [citation] }] });
  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: /Policy review/ }).click();
  await page.locator(".automation-history button").first().click();
  await expect(page.getByText("This result is hidden because a source or its access changed.")).toBeVisible();
  await expect(page.getByText("MUST NOT BE DISPLAYED")).toHaveCount(0);
  await expect(page.getByText(citation.quote)).toHaveCount(0);
});

test("connector creation submits only a configured source ID and sync displays real returned counts", async ({ page }) => {
  await setup(page, true);
  let body: Record<string, unknown> | undefined;
  let connected: unknown[] = [];
  await page.route("**/api/v1/automation/connectors", route => {
    if (route.request().method() === "POST") { body = route.request().postDataJSON(); connected = [{ ...body, id: "connector-1", revision: 1, lastStatus: "never", lastSyncedOnUtc: null }]; return route.fulfill({ json: connected[0] }); }
    return route.fulfill({ json: connected });
  });
  const sync = { id: "sync-1", connectorId: "connector-1", status: "completed", startedOnUtc: "2026-12-05T10:00:00Z", completedOnUtc: "2026-12-05T10:00:01Z", imported: 2, updated: 1, unchanged: 3, missing: 0, errorCode: null };
  let synced = false;
  await page.route("**/api/v1/automation/connectors/connector-1/sync", route => { synced = true; return route.fulfill({ json: sync }); });
  await page.route("**/api/v1/automation/connectors/connector-1/syncs", route => route.fulfill({ json: synced ? [sync] : [] }));
  await page.goto("/knowledge/automation");
  await page.getByRole("button", { name: "Document sources", exact: true }).click();
  await page.getByRole("button", { name: "Add connector", exact: true }).click();
  await page.getByLabel("Connector name").fill("Approved policies import");
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Approved policies import" })).toBeVisible();
  expect(body).toEqual({ name: "Approved policies import", sourceId: "approved", collectionId: collection.id });
  await page.getByRole("button", { name: "Sync now", exact: true }).click();
  await expect(page.locator(".automation-sync")).toBeVisible();
  await expect(page.locator(".automation-sync dd")).toHaveText(["2", "1", "3", "0"]);
});

test("Arabic mobile workflow editor is usable and non-admins never query connector sources", async ({ page }) => {
  await setup(page, false, "ar-OM");
  await page.setViewportSize({ width: 390, height: 844 });
  let sourceRequests = 0;
  page.on("request", request => { if (request.url().includes("/automation/sources")) sourceRequests++; });
  await page.goto("/knowledge/automation");
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await page.getByRole("button", { name: "مسار جديد", exact: true }).click();
  await expect(page.getByLabel("اسم المسار", { exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: "مصادر المستندات", exact: true })).toHaveCount(0);
  expect(sourceRequests).toBe(0);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  await page.screenshot({ path: "test-results/automation-ar-mobile-dark.png", fullPage: true });
});
