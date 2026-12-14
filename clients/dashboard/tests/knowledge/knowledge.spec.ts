import { test, expect, type Page } from "@playwright/test";
import { installShellMocks, SHELL_PERMISSIONS } from "../helpers/shell-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { mockJsonResponse } from "../helpers/api-mocks";

// Isolated UI contract tests. Real-provider integration is a separate live check.
const collection = {
  id: "collection-1",
  name: "Operating policy",
  description: "Approved procedures",
  visibility: "private",
  ownerId: "u-test-1",
  allowedUserIds: [],
  canManage: true,
  documentCount: 1,
  revision: 1,
};
const document = {
  id: "document-1",
  collectionId: "collection-1",
  title: "Leave policy",
  fileName: "leave-policy.txt",
  contentType: "text/plain",
  version: 1,
  status: "ready",
  chunkCount: 1,
  createdOnUtc: "2026-12-05T08:00:00Z",
};
const citation = {
  number: 1,
  documentId: "document-1",
  documentVersion: 1,
  title: "Leave policy",
  fileName: "leave-policy.txt",
  chunkId: "chunk-1",
  pageNumber: null,
  section: "1",
  quote: "Annual leave is 30 days.",
  score: 1,
  sourceUrl: "/api/v1/knowledge/documents/document-1",
};
const status = {
  retrievalMode: "lexical",
  generationProvider: "OpenAICompatible",
  model: "local-test-model",
  modelAvailable: true,
  supportedFormats: ["txt", "md", "docx"],
  maxUploadBytes: 10485760,
  limitations: [],
};
const message = {
  id: "message-1",
  question: "How many days of annual leave?",
  answer: "Annual leave is 30 days. [1]",
  task: "answer",
  createdOnUtc: "2026-12-05T08:00:00Z",
  citations: [citation],
  accessRevoked: false,
};

async function setup(page: Page, locale = "en-US") {
  await seedAuthedSession(page, TEST_USER);
  await page.addInitScript((language) => {
    localStorage.setItem("GhaylAI.dashboard.lng", language);
  }, locale);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", [
    ...SHELL_PERMISSIONS,
    "Permissions.Knowledge.Read",
    "Permissions.Knowledge.Manage",
    "Permissions.Knowledge.Ask",
  ]);
  await mockJsonResponse(page, "**/api/v1/knowledge/status", status);
  await mockJsonResponse(page, "**/api/v1/knowledge/collections", [collection]);
  await mockJsonResponse(
    page,
    "**/api/v1/knowledge/collections/collection-1/documents",
    [document],
  );
  await mockJsonResponse(page, "**/api/v1/knowledge/conversations", []);
  await mockJsonResponse(page, "**/api/v1/knowledge/documents/document-1/versions/1/review", {
    version: 1, status: "unsubmitted", isOwner: true, isDirectActor: true,
  });
  await mockJsonResponse(page, "**/api/v1/knowledge/documents/document-1*", {
    ...document,
    sections: [
      {
        chunkId: "chunk-1",
        text: citation.quote,
        pageNumber: null,
        section: "1",
        ordinal: 0,
      },
    ],
  });
}

test("corrects a document through an explicit version replacement", async ({ page }) => {
  await setup(page);
  let replacement: Record<string, unknown> | undefined;
  await page.route("**/api/v1/knowledge/collections/collection-1/documents/text", async (route) => {
    replacement = route.request().postDataJSON();
    expect(route.request().headers().tenant).toBe("acme");
    return route.fulfill({ json: { ...document, version: 2 } });
  });
  await page.goto("/knowledge/library");
  await page.getByRole("button", { name: "Save a new version", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("Answers that used the previous version will be hidden");
  await dialog.getByRole("button", { name: "Paste text", exact: true }).click();
  await dialog.getByRole("button", { name: "Load text to correct", exact: true }).click();
  await expect(dialog.getByLabel("Document text", { exact: true })).toHaveValue(citation.quote);
  await dialog.getByLabel("Document text", { exact: true }).fill("Annual leave is 31 days.");
  await dialog.getByRole("button", { name: "Save a new version", exact: true }).click();
  await expect(dialog).toHaveCount(0);
  expect(replacement).toEqual({ title: document.title, text: "Annual leave is 31 days.", documentId: document.id, expectedVersion: 1 });
});

test("keeps an edited document available for recovery when its version conflicts", async ({ page }) => {
  await setup(page);
  await page.route("**/api/v1/knowledge/collections/collection-1/documents/text", (route) =>
    route.fulfill({ status: 409, json: { title: "Conflict", status: 409, detail: "The document changed while it was being replaced. Reload it and retry." } }));
  await page.goto("/knowledge/library");
  await page.getByRole("button", { name: "Save a new version", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Paste text", exact: true }).click();
  await dialog.getByLabel("Document text", { exact: true }).fill("My reviewed correction.");
  await dialog.getByRole("button", { name: "Save a new version", exact: true }).click();
  await expect(dialog.getByRole("alert")).toContainText("Reload it and retry");
  await expect(dialog.getByLabel("Document text", { exact: true })).toHaveValue("My reviewed correction.");
});

test("creates a private collection and indexes pasted text through the authenticated API", async ({
  page,
}) => {
  await setup(page);
  const collections: unknown[] = [];
  let collectionBody: Record<string, unknown> | undefined;
  let textBody: Record<string, unknown> | undefined;
  let documentAdded = false;
  await page.route("**/api/v1/knowledge/collections", async (route) => {
    if (route.request().method() === "POST") {
      collectionBody = route.request().postDataJSON();
      expect(route.request().headers().tenant).toBe("acme");
      expect(route.request().headers().authorization).toMatch(/^Bearer /);
      collections.push({ ...collection, ...collectionBody, documentCount: 0 });
      return route.fulfill({ json: collections[0] });
    }
    return route.fulfill({ json: collections });
  });
  await page.route(
    "**/api/v1/knowledge/collections/collection-1/documents",
    (route) => route.fulfill({ json: documentAdded ? [document] : [] }),
  );
  await page.route(
    "**/api/v1/knowledge/collections/collection-1/documents/text",
    (route) => {
      textBody = route.request().postDataJSON();
      documentAdded = true;
      return route.fulfill({ json: document });
    },
  );
  await page.goto("/knowledge/library");
  await page
    .getByRole("button", { name: "New collection", exact: true })
    .first()
    .click();
  await page
    .getByLabel("Collection name", { exact: true })
    .fill("Operating policy");
  await page
    .getByRole("button", { name: "Create collection", exact: true })
    .click();
  await expect(
    page.getByRole("heading", { name: "Operating policy" }),
  ).toBeVisible();
  expect(collectionBody).toMatchObject({
    name: "Operating policy",
    visibility: "private",
    allowedUserIds: [],
  });
  await page.getByRole("button", { name: "Add document", exact: true }).click();
  await page.getByRole("button", { name: "Paste text", exact: true }).click();
  await page.getByLabel("Document title", { exact: true }).fill("Leave policy");
  await page.getByLabel("Document text", { exact: true }).fill(citation.quote);
  await page
    .getByRole("button", { name: "Add to knowledge", exact: true })
    .click();
  await expect(
    page.getByRole("button", { name: "Leave policy", exact: true }),
  ).toBeVisible();
  expect(textBody).toEqual({ title: "Leave policy", text: citation.quote });
});

test("sends the scoped question and opens a fresh authorized citation", async ({
  page,
}) => {
  await page.clock.install();
  await setup(page);
  await page.addInitScript(() => localStorage.setItem("GhaylAI.theme", "light"));
  await page.setViewportSize({ width: 1440, height: 1000 });
  let request: Record<string, unknown> | undefined;
  await mockJsonResponse(
    page,
    "**/api/v1/knowledge/conversations/conversation-1",
    {
      id: "conversation-1",
      title: message.question,
      collectionId: "collection-1",
      messages: [message],
    },
  );
  await page.route("**/api/v1/knowledge/ask", (route) => {
    request = route.request().postDataJSON();
    return route.fulfill({
      json: {
        answer: message.answer,
        refused: false,
        reason: null,
        citations: [citation],
        conversationId: "conversation-1",
        model: status.model,
        generationMode: "local-model",
        retrievalMode: "lexical",
      },
    });
  });
  await page.goto("/");
  await expect(page.getByLabel("Your question", { exact: true })).toHaveAttribute("maxlength", "2000");
  await page.locator("#chat-collection").selectOption("collection-1");
  await page
    .getByLabel("Your question", { exact: true })
    .fill(message.question);
  await page
    .getByRole("button", { name: "Send question", exact: true })
    .click();
  await expect(page.getByText(message.answer, { exact: true })).toBeVisible();
  await page.screenshot({
    path: "test-results/ghayl-ai-en-desktop-light.png",
    fullPage: true,
  });
  expect(request).toMatchObject({
    question: message.question,
    collectionId: "collection-1",
    task: "answer",
    language: "en",
  });
  const sourceRequest = page.waitForRequest((req) =>
    req.url().includes("/knowledge/documents/document-1"),
  );
  await page.locator(".knowledge-source-card").click();
  await sourceRequest;
  await expect(
    page.getByRole("dialog").getByText(citation.quote, { exact: true }),
  ).toBeVisible();
  const review = page.getByRole("region", { name: "Institutional source review" });
  await expect(review.getByRole("button", { name: "Submit for review" })).toBeVisible();
  await expect(review.getByRole("button", { name: "Approve this version" })).toHaveCount(0);
  const reviewPath = "**/api/v1/knowledge/documents/document-1/versions/1/review";
  let submitted = false;
  await page.route(reviewPath, route => route.fulfill({
    json: { version: 1, status: submitted ? "pending" : "unsubmitted", isOwner: true, isDirectActor: true },
  }));
  await page.route(`${reviewPath}/submit`, route => {
    expect(route.request().method()).toBe("POST");
    submitted = true;
    return route.fulfill({ json: { version: 1, status: "pending", isOwner: true, isDirectActor: true } });
  });
  await review.getByRole("button", { name: "Submit for review" }).click();
  await expect(review.getByRole("button", { name: "Withdraw this version" })).toBeVisible();
  await expect(review.getByRole("button", { name: "Approve this version" })).toHaveCount(0);
  await page.route(reviewPath, route => route.fulfill({
    json: { version: 1, status: "withdrawn", isOwner: true, isDirectActor: true },
  }));
  await page.clock.fastForward(16_000);
  await expect(review).toContainText("was withdrawn");
  await page.route(/\/knowledge\/documents\/document-1(?:\?.*)?$/, route => route.fulfill({ status: 404 }));
  await page.clock.fastForward(16_000);
  await expect(page.getByRole("dialog").getByText(citation.quote, { exact: true })).toHaveCount(0);
  await expect(review).toHaveCount(0);
});

for (const locale of ["ar-OM", "en-US"]) {
  test(`citation context is bounded and disappears when the chunk is missing · ${locale}`, async ({ page }) => {
    const ar = locale === "ar-OM";
    await page.clock.install();
    await page.setViewportSize({ width: ar ? 375 : 1200, height: 850 });
    await setup(page, locale);
    await mockJsonResponse(page, "**/api/v1/knowledge/search", [citation]);
    let missing = false;
    const sections = ["Too early", "Before", citation.quote, "After", "Too late"].map((text, ordinal) => ({
      text, ordinal, section: ordinal === 3 ? "OCR" : String(ordinal + 1),
      pageNumber: null, chunkId: ordinal === 2 ? citation.chunkId : "other-" + ordinal,
    }));
    await page.route("**/api/v1/knowledge/documents/document-1?version=1", route => route.fulfill({
      json: { ...document, sections: missing ? sections.slice(3) : sections },
    }));
    await page.goto("/");
    await page.locator(".knowledge-mode-switch").getByRole("button", { name: ar ? "البحث" : "Search", exact: true }).click();
    await page.locator("#knowledge-search").fill("annual leave");
    await page.locator(".knowledge-search-form").getByRole("button", { name: ar ? "بحث" : "Search", exact: true }).click();
    await page.locator(".knowledge-source-card").click();
    const dialog = page.getByRole("dialog");
    const passages = dialog.locator(".knowledge-source-section p");
    await expect(passages).toHaveText([citation.quote]);
    const show = dialog.getByRole("button", { name: ar ? "عرض المقاطع المجاورة" : "Show surrounding passages" });
    await show.press("Enter");
    await expect(passages).toHaveText(["Before", citation.quote, "After"]);
    await expect(dialog.locator("[data-cited] p")).toHaveText(citation.quote);
    await expect(dialog.getByRole("note")).toBeVisible();
    await dialog.getByRole("button", { name: ar ? "عرض المقطع المستشهد به فقط" : "Show cited passage only" }).click();
    await expect(passages).toHaveText([citation.quote]);
    await show.click();
    missing = true;
    await page.clock.fastForward(16_000);
    await expect(passages).toHaveCount(0);
    await expect(dialog.getByText(ar ? /لم يعد هذا المصدر متاحًا لك/ : /no longer accessible/).first()).toBeVisible();
  });
}

test("offline generation leaves search usable and a stale citation never substitutes a new version", async ({
  page,
}) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/knowledge/status", {
    ...status,
    modelAvailable: false,
  });
  await page.route("**/api/v1/knowledge/search", (route) => {
    // The API accepts 1..10. A permissive fixture previously hid limit:12.
    const body = route.request().postDataJSON();
    expect(body.limit).toBe(10);
    return route.fulfill({ json: [citation] });
  });
  await mockJsonResponse(page, "**/api/v1/knowledge/documents/document-1*", {
    ...document,
    version: 2,
    sections: [
      {
        chunkId: "chunk-2",
        text: "NEW VERSION MUST NOT REPLACE THE CITATION",
        pageNumber: null,
        section: "1",
        ordinal: 0,
      },
    ],
  });
  await page.goto("/");
  await page
    .getByLabel("Your question", { exact: true })
    .fill(message.question);
  await expect(
    page.getByRole("button", { name: "Send question", exact: true }),
  ).toBeDisabled();
  await page
    .locator(".knowledge-mode-switch")
    .getByRole("button", { name: "Search", exact: true })
    .click();
  await page
    .getByRole("textbox", { name: "Search documents", exact: true })
    .fill("annual leave");
  await page
    .locator(".knowledge-search-form")
    .getByRole("button", { name: "Search", exact: true })
    .click();
  await expect(page.getByText(citation.quote, { exact: true })).toBeVisible();
  await page.locator(".knowledge-source-card").click();
  await expect(
    page
      .getByRole("dialog")
      .getByText(
        "This source is no longer accessible or its version has changed.",
      ),
  ).toBeVisible();
  await expect(
    page
      .getByRole("dialog")
      .getByText("NEW VERSION MUST NOT REPLACE THE CITATION"),
  ).toHaveCount(0);
});

test("Arabic mobile and dark mode retain localized actions and fit the viewport", async ({
  page,
}) => {
  await setup(page, "ar-OM");
  await page.addInitScript(() => localStorage.setItem("GhaylAI.theme", "dark"));
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/");
  await expect(
    page.getByRole("heading", { name: "العمل الجيد يبدأ بإجابة موثوقة." }),
  ).toBeVisible();
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.locator("html")).toHaveClass(/dark/);
  expect(
    await page.evaluate(
      () => window.document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await page.screenshot({
    path: "test-results/ghayl-ai-ar-mobile-dark.png",
    fullPage: true,
  });
  await page.goto("/knowledge/library");
  await expect(
    page.getByRole("button", { name: "إضافة مستند", exact: true }),
  ).toBeVisible();
  await page.getByRole("button", { name: "إضافة مستند", exact: true }).click();
  await expect(
    page.getByRole("button", { name: "اختر ملفًا", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByText("لم يُختر ملف بعد", { exact: true }),
  ).toBeVisible();
  expect(
    await page.evaluate(
      () => window.document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
});

test("accounts without Knowledge.Read do not load collection or document data", async ({
  page,
}) => {
  await setup(page);
  await mockJsonResponse(
    page,
    "**/api/v1/identity/permissions",
    SHELL_PERMISSIONS,
  );
  let knowledgeRequests = 0;
  page.on("request", (req) => {
    if (req.url().includes("/api/v1/knowledge/")) knowledgeRequests++;
  });
  await page.goto("/");
  await expect(
    page.getByText(
      "Your account does not have permission to use this part of the knowledge workspace.",
    ),
  ).toBeVisible();
  expect(knowledgeRequests).toBe(0);
});

for (const [mode, label] of [
  ["lexical", "Text search"],
  ["semantic", "Search by meaning"],
  ["hybrid", "Meaning and text search"],
] as const) {
  test(`services display the server's ${mode} mode`, async ({ page }) => {
    await setup(page);
    await mockJsonResponse(page, "**/api/v1/knowledge/status", {
      ...status,
      retrievalMode: mode,
      embeddingModel: mode === "lexical" ? null : "ghayl-embed",
      embeddingAvailable: mode === "lexical" ? null : true,
    });
    await page.goto("/knowledge/settings");
    const searchCard = page.locator(".knowledge-service-card").filter({
      has: page.getByRole("heading", { name: "Document search", exact: true }),
    });
    await expect(searchCard.locator(".knowledge-status-label")).toHaveText(label);
    if (mode !== "lexical") {
      await expect(searchCard.getByText("ghayl-embed", { exact: true })).toBeVisible();
      await expect(searchCard.getByText("Search model ready", { exact: true })).toBeVisible();
    }
  });
}

test("unavailable semantic retrieval requires an explicit text-search choice", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/knowledge/status", {
    ...status,
    retrievalMode: "hybrid",
    embeddingModel: "ghayl-embed",
    embeddingAvailable: false,
  });
  let searchBody: Record<string, unknown> | undefined;
  await page.route("**/api/v1/knowledge/search", (route) => {
    searchBody = route.request().postDataJSON();
    return route.fulfill({ json: [citation] });
  });
  await page.goto("/");
  await page.getByLabel("Your question", { exact: true }).fill(message.question);
  await expect(page.getByRole("button", { name: "Send question", exact: true })).toBeDisabled();
  await expect(page.getByText("Search by meaning is unavailable. Select Text search to continue using matching words.", { exact: true })).toBeVisible();
  await page.locator(".knowledge-mode-switch").getByRole("button", { name: "Search", exact: true }).click();
  await page.locator("#knowledge-search").fill("annual leave");
  const searchButton = page.locator(".knowledge-search-form").getByRole("button", { name: "Search", exact: true });
  await expect(searchButton).toBeDisabled();
  await page.getByLabel("Search method", { exact: true }).selectOption("lexical");
  await searchButton.click();
  await expect(page.getByText(citation.quote, { exact: true })).toBeVisible();
  expect(searchBody).toMatchObject({ query: "annual leave", limit: 10, mode: "lexical" });
  await page.locator(".knowledge-mode-switch").getByRole("button", { name: "Conversation", exact: true }).click();
  await expect(page.getByRole("button", { name: "Send question", exact: true })).toBeEnabled();
});

test("Arabic search service failures show localized guidance without provider diagnostics", async ({ page }) => {
  await setup(page, "ar-OM");
  await mockJsonResponse(page, "**/api/v1/knowledge/status", {
    ...status,
    retrievalMode: "semantic",
    embeddingModel: "ghayl-embed",
    embeddingAvailable: true,
  });
  await page.route("**/api/v1/knowledge/search", (route) => route.fulfill({
    status: 503,
    json: { status: 503, title: "Unavailable", detail: "PRIVATE PROVIDER DIAGNOSTIC" },
  }));
  await page.goto("/");
  await page.locator(".knowledge-mode-switch").getByRole("button", { name: "البحث", exact: true }).click();
  await page.locator("#knowledge-search").fill("الإجازة السنوية");
  await page.locator(".knowledge-search-form").getByRole("button", { name: "بحث", exact: true }).click();
  await expect(page.getByText("خدمة البحث غير متاحة. حاول مجددًا أو اختر «بحث بالكلمات».", { exact: true })).toBeVisible();
  await expect(page.getByText("PRIVATE PROVIDER DIAGNOSTIC")).toHaveCount(0);

  await page.route("**/api/v1/knowledge/search", (route) => route.fulfill({
    status: 503,
    json: {
      status: 503,
      code: "The semantic search timed out. Select a smaller collection, use lexical search, or retry.",
      detail: "PRIVATE PROVIDER DIAGNOSTIC",
    },
  }));
  await page.getByRole("button", { name: "إعادة المحاولة", exact: true }).click();
  await expect(page.getByRole("alert").filter({ hasText: "انتهت مهلة البحث بالمعنى" })).toBeVisible();
  await expect(page.locator("#knowledge-search")).toHaveValue("الإجازة السنوية");
  await expect(page.getByText("PRIVATE PROVIDER DIAGNOSTIC")).toHaveCount(0);
});

test("busy generation keeps the question available for manual retry", async ({ page }) => {
  await setup(page);
  await page.route("**/api/v1/knowledge/ask", (route) => route.fulfill({
    status: 503,
    json: {
      status: 503,
      code: "The local model is busy. Try again shortly; document search remains available.",
      detail: "PRIVATE PROVIDER DIAGNOSTIC",
    },
  }));
  await page.goto("/");
  const question = page.getByLabel("Your question", { exact: true });
  const send = page.getByRole("button", { name: "Send question", exact: true });
  await question.fill(message.question);
  await send.click();
  await expect(page.getByRole("alert").filter({ hasText: "The local model is busy." })).toBeVisible();
  await expect(question).toHaveValue(message.question);
  await expect(send).toBeEnabled();
  await expect(page.getByText("PRIVATE PROVIDER DIAGNOSTIC")).toHaveCount(0);
});
