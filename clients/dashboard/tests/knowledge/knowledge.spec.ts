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
    localStorage.setItem("fsh.dashboard.lng", language);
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
  await setup(page);
  await page.addInitScript(() => localStorage.setItem("fsh.theme", "light"));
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
});

test("offline generation leaves search usable and a stale citation never substitutes a new version", async ({
  page,
}) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/knowledge/status", {
    ...status,
    modelAvailable: false,
  });
  await mockJsonResponse(page, "**/api/v1/knowledge/search", [citation]);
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
  await page.addInitScript(() => localStorage.setItem("fsh.theme", "dark"));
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
