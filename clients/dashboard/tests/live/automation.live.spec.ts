import { randomUUID } from "node:crypto";
import { test as base, expect, type Page, type Response, type TestInfo } from "@playwright/test";
import type { KnowledgeCollection, KnowledgeDocument } from "../../src/api/knowledge";
import type { Connector, KnowledgeWorkflow, Source, WorkflowRun } from "../../src/api/automation";

// Real API and UI only. Run against the runner's isolated development tenant.
// This file never writes source files, synchronizes folders, or asks an LLM.
type ResourceKind = "collection" | "workflow" | "connector";
type OwnedResource = { kind: ResourceKind; id: string };
type Intent = { kind: ResourceKind; name: string; collectionId?: string; id?: string };
type Session = { origin: string; accessToken: string; tenant: string };
type LiveState = { page: Page; session?: Session; intents: Intent[]; owned: OwnedResource[] };

const paths: Record<ResourceKind, string> = {
  collection: "/api/v1/knowledge/collections",
  workflow: "/api/v1/automation/workflows",
  connector: "/api/v1/automation/connectors",
};

function loopbackOrigin(value: string): string {
  const url = new URL(value);
  if (!["http:", "https:"].includes(url.protocol) ||
      !["localhost", "127.0.0.1", "[::1]"].includes(url.hostname) ||
      url.username || url.password) {
    throw new Error("Live feature tests require a loopback development origin.");
  }
  return url.origin;
}

// Native fetch avoids recording Authorization headers in Playwright API traces.
// Neither tokens nor server response bodies are included in thrown diagnostics.
async function api<T>(state: LiveState, method: string, path: string,
  body?: unknown, expected = [200], timeout = 30_000): Promise<T> {
  if (!state.session) throw new Error("The live test has no authenticated session.");
  const { origin, accessToken, tenant } = state.session;
  let response: globalThis.Response;
  try {
    response = await fetch(`${origin}${path}`, {
      method,
      headers: { Authorization: `Bearer ${accessToken}`, tenant,
        "Accept-Language": "en-US", ...(body === undefined ? {} : { "Content-Type": "application/json" }) },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      redirect: "error",
      signal: AbortSignal.timeout(timeout),
    });
  } catch {
    throw new Error(`Live API ${method} ${path} failed or timed out; credentials omitted.`);
  }
  if (!expected.includes(response.status)) {
    throw new Error(`Live API ${method} ${path} returned HTTP ${response.status}.`);
  }
  if (response.status === 204 || response.status === 404) return undefined as T;
  try {
    return await response.json() as T;
  } catch {
    throw new Error(`Live API ${method} ${path} did not return the expected JSON.`);
  }
}

function remember(state: LiveState, intent: Intent, id: string) {
  if (!id || typeof id !== "string") throw new Error("A created test resource did not include an ID.");
  intent.id = id;
  if (!state.owned.some(resource => resource.kind === intent.kind && resource.id === id)) {
    state.owned.push({ kind: intent.kind, id });
  }
}

async function cleanup(state: LiveState, info: TestInfo) {
  const failures: string[] = [];
  const deleted: OwnedResource[] = [];
  // A UI save can reach the server just before a UI assertion/response waiter
  // fails. Recover only this test's full UUID name, never a prefix or all rows.
  if (state.session) {
    for (const intent of state.intents.filter(value => !value.id)) {
      try {
        const rows = await api<Array<{ id: string; name: string; collectionId?: string;
          canManage?: boolean; steps?: Array<{ collectionId: string }> }>>(
          state, "GET", paths[intent.kind], undefined, [200], 12_000);
        for (const row of rows.filter(value => value.name === intent.name)) {
          const matches = intent.kind === "collection" ? row.canManage === true
            : intent.kind === "connector" ? row.collectionId === intent.collectionId
            : row.steps?.every(step => step.collectionId === intent.collectionId) === true;
          if (matches) remember(state, intent, row.id);
        }
      } catch {
        failures.push(`Could not recover the test's pending ${intent.kind} save.`);
      }
    }
    // The collection owns its synthetic document. Delete workflows/connectors
    // before deleting that collection; the API cascades their run/sync records.
    const order: Record<ResourceKind, number> = { workflow: 0, connector: 1, collection: 2 };
    for (const resource of [...state.owned].sort((a, b) => order[a.kind] - order[b.kind])) {
      try {
        await api(state, "DELETE", `${paths[resource.kind]}/${encodeURIComponent(resource.id)}`,
          undefined, [200, 204, 404], 12_000);
        deleted.push(resource);
      } catch {
        failures.push(`Could not delete test ${resource.kind} ${resource.id}.`);
      }
    }
  }
  await info.attach("automation-cleanup", {
    body: Buffer.from(JSON.stringify({ status: failures.length ? "FAILED" : "COMPLETED", deleted, failures }, null, 2)),
    contentType: "application/json",
  });
  state.session = undefined;
  if (failures.length) throw new Error(`Live automation cleanup failed: ${failures.join(" ")}`);
}

const test = base.extend<{ live: LiveState }>({
  live: [async ({ page }, provide, info) => {
    const state: LiveState = { page, intents: [], owned: [] };
    try { await provide(state); }
    finally { await cleanup(state, info); }
  }, { timeout: 120_000 }],
});

async function login(state: LiveState) {
  const { page } = state;
  const email = process.env.GHAYL_AI_E2E_EMAIL;
  const password = process.env.GHAYL_AI_E2E_PASSWORD;
  const tenant = process.env.GHAYL_AI_E2E_TENANT ?? "acme";
  if (!email || !password) {
    throw new Error("Enabled feature tests require GHAYL_AI_E2E_EMAIL and GHAYL_AI_E2E_PASSWORD.");
  }
  loopbackOrigin(process.env.GHAYL_AI_E2E_BASE_URL ?? "http://localhost:5174");
  await page.goto("/login");
  await page.evaluate(() => {
    localStorage.setItem("GhaylAI.dashboard.lng", "en-US");
    localStorage.setItem("GhaylAI.theme", "light");
  });
  await page.reload();
  // Verify runtime API routing before submitting the development credentials.
  const runtime = await page.evaluate(async () => {
    const response = await fetch("/config.json", { redirect: "error" });
    if (!response.ok) throw new Error("Runtime configuration could not be read.");
    return await response.json() as { apiBase?: string };
  });
  const origin = loopbackOrigin(new URL(runtime.apiBase || "/", page.url()).href);
  let issued: Response;
  try {
    await page.locator("#tenant").fill(tenant);
    await page.locator("#email").fill(email);
    await page.locator("#password").fill(password);
    [issued] = await Promise.all([
      page.waitForResponse(response => new URL(response.url()).pathname === "/api/v1/identity/token/issue"
        && response.request().method() === "POST", { timeout: 30_000 }),
      page.getByRole("button", { name: "Sign in", exact: true }).click(),
    ]);
  } catch {
    throw new Error("Live feature sign-in did not complete; credential details omitted.");
  }
  if (!issued.ok() || new URL(issued.url()).origin !== origin) {
    throw new Error(`Live feature sign-in failed (HTTP ${issued.status()}).`);
  }
  const tokens = await issued.json() as { accessToken?: string };
  if (!tokens.accessToken) throw new Error("Live feature sign-in returned no access token.");
  state.session = { origin, accessToken: tokens.accessToken, tenant };
  await expect.poll(() => page.evaluate(() => Boolean(localStorage.getItem("GhaylAI.dashboard.accessToken"))))
    .toBe(true);
  await page.goto("/knowledge/automation");
  await expect(page.getByRole("heading", { name: "Knowledge workflows", exact: true })).toBeVisible();
}

async function createCollection(state: LiveState, name: string) {
  const intent: Intent = { kind: "collection", name };
  state.intents.push(intent);
  const collection = await api<KnowledgeCollection>(state, "POST", paths.collection, {
    name, description: "Disposable live feature acceptance fixture.", visibility: "private", allowedUserIds: [],
  }, [200, 201]);
  remember(state, intent, collection.id);
  expect(collection.visibility).toBe("private");
  expect(collection.canManage).toBe(true);
  return collection;
}

async function capture(page: Page, info: TestInfo, name: string) {
  const path = info.outputPath(`${name}.png`);
  await page.screenshot({ path, fullPage: true, animations: "disabled" });
  await info.attach(name, { path, contentType: "image/png" });
}

function matchesApi(response: Response, path: string, method: string) {
  return new URL(response.url()).pathname === path && response.request().method() === method;
}

test.use({ trace: "off", video: "off" });

test.describe("feature live automation", () => {
  test.skip(process.env.GHAYL_AI_E2E_FEATURES !== "true", "Set GHAYL_AI_E2E_FEATURES=true for isolated real feature checks.");

  test("feature retrieves an actual source, reloads run history, and hides a deleted source", async ({ live }, info) => {
    test.setTimeout(180_000);
    const { page } = live;
    const suffix = randomUUID();
    const workflowName = `Feature workflow ${suffix}`;
    const title = "Synthetic retention policy · سياسة الحفظ التجريبية";
    const marker = `FEATURE${suffix.replaceAll("-", "")}`;
    const text = `Retention policy\nRetain synthetic acceptance records for seven years. Reference ${marker}.\nتُحفظ سجلات الاختبار الاصطناعية سبع سنوات.`;
    let askRequests = 0;
    page.on("request", request => {
      if (new URL(request.url()).pathname === "/api/v1/knowledge/ask" && request.method() === "POST") askRequests++;
    });
    await login(live);
    const collection = await createCollection(live, `Feature collection ${suffix}`);
    const document = await api<KnowledgeDocument>(live, "POST", `${paths.collection}/${collection.id}/documents/text`,
      { title, text }, [200, 201]);
    expect(document.version).toBe(1);
    expect(document.chunkCount).toBeGreaterThan(0);

    await page.reload();
    await page.getByRole("button", { name: "New workflow", exact: true }).click();
    await page.getByLabel("Workflow name", { exact: true }).fill(workflowName);
    const step = page.getByRole("group", { name: "Step 1", exact: true });
    await step.getByLabel("Step name", { exact: true }).fill("Find the synthetic retention rule");
    await step.getByLabel("Task", { exact: true }).selectOption("retrieve");
    await step.getByLabel("Knowledge collection", { exact: true }).selectOption(collection.id);
    await step.getByLabel("Instructions for this step", { exact: true }).fill(marker);
    await step.getByLabel("Search method", { exact: true }).selectOption("lexical");
    const intent: Intent = { kind: "workflow", name: workflowName, collectionId: collection.id };
    live.intents.push(intent);
    const [savedResponse] = await Promise.all([
      page.waitForResponse(response => matchesApi(response, paths.workflow, "POST")),
      page.getByRole("button", { name: "Save", exact: true }).click(),
    ]);
    expect(savedResponse.ok()).toBe(true);
    const workflow = await savedResponse.json() as KnowledgeWorkflow;
    remember(live, intent, workflow.id);
    expect(workflow.steps).toMatchObject([{ task: "retrieve", retrievalMode: "lexical", collectionId: collection.id, prompt: marker }]);
    expect(workflow.steps).toHaveLength(1);
    await expect(page.getByRole("heading", { name: workflowName, exact: true })).toBeVisible();

    await page.getByRole("button", { name: "Run workflow", exact: true }).click();
    const review = page.getByRole("dialog", { name: "Review this workflow run" });
    await expect(review).toContainText(workflow.id);
    await expect(review).toContainText(`Revision ${workflow.revision}`);
    await expect(review).toContainText("Find the synthetic retention rule");
    const [runResponse] = await Promise.all([
      page.waitForResponse(response => matchesApi(response, `${paths.workflow}/${workflow.id}/runs`, "POST")),
      review.getByRole("button", { name: "Confirm run", exact: true }).click(),
    ]);
    expect(new URL(runResponse.url()).searchParams.get("expectedRevision")).toBe(String(workflow.revision));
    expect(runResponse.ok()).toBe(true);
    const run = await runResponse.json() as WorkflowRun;
    expect(run.status).toBe("completed");
    expect(run.workflowRevision).toBe(workflow.revision);
    expect(run.steps).toHaveLength(1);
    expect(run.steps[0]).toMatchObject({ task: "retrieve", status: "completed", answer: "", conversationId: null, accessRevoked: false });
    expect(run.steps[0].citations.some(source => source.documentId === document.id
      && source.documentVersion === document.version && source.quote.includes(marker))).toBe(true);
    const results = page.getByRole("region", { name: "Run results", exact: true });
    await expect(results).toContainText(marker);
    await capture(page, info, "automation-01-live-retrieval-desktop-light");

    await results.getByRole("button").filter({ hasText: title }).first().click();
    await expect(page.getByRole("dialog")).toContainText("seven years");
    await expect(page.getByRole("dialog")).toContainText(marker);
    await capture(page, info, "automation-02-live-authorized-source");
    await page.keyboard.press("Escape");

    await page.reload();
    await page.locator(".automation-item").filter({ hasText: workflowName }).click();
    const [historyResponse] = await Promise.all([
      page.waitForResponse(response => matchesApi(response, `/api/v1/automation/runs/${run.id}`, "GET")),
      page.locator(".automation-history button").first().click(),
    ]);
    expect(historyResponse.ok()).toBe(true);
    const history = await historyResponse.json() as WorkflowRun;
    expect(history.id).toBe(run.id);
    expect(history.steps[0].citations).toEqual(run.steps[0].citations);
    await expect(results).toContainText(marker);

    await page.evaluate(() => {
      localStorage.setItem("GhaylAI.dashboard.lng", "ar-OM");
      localStorage.setItem("GhaylAI.theme", "dark");
    });
    await page.setViewportSize({ width: 390, height: 844 });
    await page.reload();
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.locator("html")).toHaveClass(/dark/);
    await page.locator(".automation-item").filter({ hasText: workflowName }).click();
    await page.locator(".automation-history button").first().click();
    const arabicResults = page.getByRole("region", { name: "نتائج التشغيل", exact: true });
    await expect(arabicResults).toContainText(marker);
    expect(await page.evaluate(() => window.document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await arabicResults.scrollIntoViewIfNeeded();
    await capture(page, info, "automation-03-live-arabic-mobile-dark-history");

    await api(live, "DELETE", `/api/v1/knowledge/documents/${document.id}`, undefined, [200, 204]);
    await page.getByRole("button", { name: "تحديث", exact: true }).click();
    await expect(arabicResults).toContainText("حُجبت هذه النتيجة لأن أحد المصادر أو صلاحية الوصول إليه تغيّرت.");
    await expect(arabicResults.locator(".automation-citations")).toHaveCount(0);
    await expect(arabicResults).not.toContainText(marker);
    await arabicResults.scrollIntoViewIfNeeded();
    await capture(page, info, "automation-04-live-history-source-removed");
    expect(askRequests).toBe(0);
    await info.attach("automation-feature-scope", {
      body: Buffer.from(JSON.stringify({ workflowId: workflow.id, runId: run.id,
        tasks: ["retrieve"], retrievalMode: "lexical", generationRequested: false,
        observedKnowledgeAskRequests: askRequests, actualSourceId: document.id,
        actualSourceVersion: document.version, historyReread: true, deletedSourceRedacted: true }, null, 2)),
      contentType: "application/json",
    });
  });

  test("feature configures the approved acceptance connector without synchronizing folders", async ({ live }, info) => {
    test.setTimeout(120_000);
    const { page } = live;
    await login(live);
    const sourceTab = page.getByRole("button", { name: "Document sources", exact: true });
    test.skip(await sourceTab.count() === 0, "This account has no connector-administration UI.");
    const sources = await api<Source[]>(live, "GET", "/api/v1/automation/sources");
    test.skip(!sources.some(source => source.id === "acceptance-source"),
      "The optional acceptance-source is not configured for this tenant; no connector or source file was changed.");
    const suffix = randomUUID();
    const collection = await createCollection(live, `Feature connector collection ${suffix}`);
    const connectorName = `Feature connector ${suffix}`;
    let syncRequests = 0;
    page.on("request", request => {
      if (/\/api\/v1\/automation\/connectors\/[^/]+\/sync$/.test(new URL(request.url()).pathname)
        && request.method() === "POST") syncRequests++;
    });
    await page.reload();
    await sourceTab.click();
    await page.getByRole("button", { name: "Add connector", exact: true }).click();
    await page.getByLabel("Connector name", { exact: true }).fill(connectorName);
    await page.getByLabel("Approved folder", { exact: true }).selectOption("acceptance-source");
    await page.getByLabel("Knowledge collection", { exact: true }).selectOption(collection.id);
    const intent: Intent = { kind: "connector", name: connectorName, collectionId: collection.id };
    live.intents.push(intent);
    const [savedResponse] = await Promise.all([
      page.waitForResponse(response => matchesApi(response, paths.connector, "POST")),
      page.getByRole("button", { name: "Save", exact: true }).click(),
    ]);
    expect(savedResponse.ok()).toBe(true);
    const connector = await savedResponse.json() as Connector;
    remember(live, intent, connector.id);
    expect(connector).toMatchObject({ sourceId: "acceptance-source", collectionId: collection.id, lastStatus: "never", lastSyncedOnUtc: null });
    await expect(page.getByRole("heading", { name: connectorName, exact: true })).toBeVisible();
    await expect(page.getByText("No syncs yet", { exact: true })).toBeVisible();
    await page.reload();
    await sourceTab.click();
    await page.locator(".automation-item").filter({ hasText: connectorName }).click();
    await expect(page.getByRole("heading", { name: connectorName, exact: true })).toBeVisible();
    await expect(page.getByText("No syncs yet", { exact: true })).toBeVisible();
    await capture(page, info, "automation-05-live-approved-connector-configuration");
    expect(syncRequests).toBe(0);
    await info.attach("automation-connector-scope", {
      body: Buffer.from(JSON.stringify({ status: "CONFIGURED_SYNC_NOT_REQUESTED", connectorId: connector.id,
        sourceId: "acceptance-source", observedSyncRequests: syncRequests,
        sourceFileWrites: 0, generationRequested: false }, null, 2)),
      contentType: "application/json",
    });
  });
});
