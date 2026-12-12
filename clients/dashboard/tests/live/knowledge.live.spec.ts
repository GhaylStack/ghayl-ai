import { test, expect, type Page, type TestInfo } from "@playwright/test";

// Run only against an isolated development tenant. The test creates a private
// collection and removes it at the end. Every operation uses the real API.
const credentials = {
  email: process.env.GHAYL_AI_E2E_EMAIL,
  password: process.env.GHAYL_AI_E2E_PASSWORD,
  tenant: process.env.GHAYL_AI_E2E_TENANT ?? "acme",
};
const documentTitle = "Annual leave policy · سياسة الإجازات";
const policy = [
  "Annual leave policy",
  "Employees receive 30 days of annual leave per year.",
  "Leave requests must be submitted 10 working days before the intended start date.",
  "The direct manager approves leave requests.",
  "سياسة الإجازة السنوية",
  "يستحق الموظف 30 يومًا من الإجازة السنوية في السنة.",
  "يجب تقديم طلب الإجازة قبل موعدها بعشرة أيام عمل.",
  "يعتمد المدير المباشر طلب الإجازة.",
].join("\n");
const question = "How many days of annual leave do employees receive per year?";

async function screenshot(page: Page, info: TestInfo, name: string) {
  const path = info.outputPath(`${name}.png`);
  await page.screenshot({ path, fullPage: true, animations: "disabled" });
  await info.attach(name, { path, contentType: "image/png" });
}

test("real login, upload, retrieval, generated tasks, source verification, and history redaction", async ({
  page,
  request,
}, info) => {
  test.skip(
    !credentials.email || !credentials.password,
    "Set GHAYL_AI_E2E_EMAIL and GHAYL_AI_E2E_PASSWORD for a seeded development account.",
  );
  const collectionName = `Live verification ${Date.now().toString(36)}`;
  const failures: string[] = [];
  let cleanup: { url: string; headers: Record<string, string> } | undefined;
  try {
  page.on("pageerror", (error) => failures.push(error.message));
  await page.goto("/login");
  await page.evaluate(() => {
    localStorage.setItem("GhaylAI.dashboard.lng", "en-US");
    localStorage.setItem("GhaylAI.theme", "light");
  });
  await page.reload();
  await page.locator("#tenant").fill(credentials.tenant);
  await page.locator("#email").fill(credentials.email!);
  await page.locator("#password").fill(credentials.password!);
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  await expect(page.locator(".knowledge-workspace")).toBeVisible({
    timeout: 60_000,
  });
  await expect(page.locator(".knowledge-model-chip")).toContainText(
    "Model ready",
    { timeout: 60_000 },
  );
  await screenshot(page, info, "01-english-desktop-light");

  await page.goto("/knowledge/library");
  await page
    .getByRole("button", { name: "New collection", exact: true })
    .first()
    .click();
  await page
    .getByLabel("Collection name", { exact: true })
    .fill(collectionName);
  await page
    .getByLabel("Description", { exact: true })
    .fill("Disposable live integration verification.");
  const collectionResponse = page.waitForResponse(
    (response) =>
      response.url().endsWith("/api/v1/knowledge/collections") &&
      response.request().method() === "POST",
  );
  await page
    .getByRole("button", { name: "Create collection", exact: true })
    .click();
  const created = await collectionResponse;
  expect(created.ok()).toBe(true);
  const collection = (await created.json()) as {
    id: string;
    visibility: string;
    canManage: boolean;
  };
  const createdHeaders = await created.request().allHeaders();
  cleanup = { url: `${created.url()}/${collection.id}`, headers: { authorization: createdHeaders.authorization, tenant: credentials.tenant } };
  expect(collection.visibility).toBe("private");
  expect(collection.canManage).toBe(true);
  await expect(
    page.getByRole("heading", { name: collectionName, exact: true }),
  ).toBeVisible();

  await page.getByRole("button", { name: "Add document", exact: true }).click();
  await page.getByLabel("Document title", { exact: true }).fill(documentTitle);
  await page.locator("#knowledge-file").setInputFiles({
    name: "annual-leave-policy.txt",
    mimeType: "text/plain",
    buffer: Buffer.from(policy, "utf8"),
  });
  const uploadResponse = page.waitForResponse(
    (response) =>
      response
        .url()
        .includes(`/knowledge/collections/${collection.id}/documents/upload`) &&
      response.request().method() === "POST",
  );
  await page
    .getByRole("button", { name: "Add to knowledge", exact: true })
    .click();
  const uploaded = await uploadResponse;
  expect(uploaded.ok()).toBe(true);
  const document = (await uploaded.json()) as {
    id: string;
    version: number;
    chunkCount: number;
  };
  expect(document.chunkCount).toBeGreaterThan(0);
  await expect(
    page.getByRole("button", { name: documentTitle, exact: true }),
  ).toBeVisible();
  await screenshot(page, info, "02-live-knowledge-library");

  await page.goto("/");
  await page.locator("#chat-collection").selectOption(collection.id);
  await page
    .locator(".knowledge-mode-switch")
    .getByRole("button", { name: "Search", exact: true })
    .click();
  await page.locator("#knowledge-search").fill("annual leave");
  await page
    .locator(".knowledge-search-form")
    .getByRole("button", { name: "Search", exact: true })
    .click();
  await expect(page.locator(".knowledge-source-card").first()).toContainText(
    documentTitle,
  );
  await page
    .locator(".knowledge-mode-switch")
    .getByRole("button", { name: "Conversation", exact: true })
    .click();
  await page.locator("#knowledge-question").fill(question);
  const answerResponse = page.waitForResponse(
    (response) =>
      response.url().endsWith("/api/v1/knowledge/ask") &&
      response.request().method() === "POST",
    { timeout: 210_000 },
  );
  await page
    .getByRole("button", { name: "Send question", exact: true })
    .click();
  const answered = await answerResponse;
  expect(answered.ok()).toBe(true);
  const answer = (await answered.json()) as {
    refused: boolean;
    answer: string;
    citations: { documentId: string; documentVersion: number }[];
    conversationId: string;
    generationMode: string;
  };
  expect(answer.refused).toBe(false);
  expect(answer.generationMode).toBe("local-model");
  expect(answer.answer).toMatch(/30|٣٠|thirty/i);
  expect(
    answer.citations.some(
      (source) =>
        source.documentId === document.id &&
        source.documentVersion === document.version,
    ),
  ).toBe(true);
  await expect(page.locator(".knowledge-answer-content").first()).toContainText(
    answer.answer,
  );
  await screenshot(page, info, "03-live-grounded-answer");
  const authorizedSource = page.waitForResponse((response) =>
    response
      .url()
      .includes(
        `/knowledge/documents/${document.id}?version=${document.version}`,
      ),
  );
  await page.locator(".knowledge-source-card").first().click();
  expect((await authorizedSource).ok()).toBe(true);
  await expect(page.getByRole("dialog")).toContainText("30 days");
  await screenshot(page, info, "04-live-authorized-source");
  await page.keyboard.press("Escape");

  // Summaries and extraction use the same authenticated document scope and
  // the real configured provider. Set this to false only for a fast answer-only smoke.
  if (process.env.GHAYL_AI_E2E_ALL_TASKS !== "false") {
    for (const task of ["summarize", "extract"] as const) {
      await page
        .getByRole("button", { name: "New conversation", exact: true })
        .click();
      await page.locator("#knowledge-task").selectOption(task);
      await page.locator("#knowledge-document").selectOption(document.id);
      await page
        .locator("#knowledge-question")
        .fill(
          task === "summarize"
            ? "Summarize the selected annual leave policy."
            : "Extract the annual leave entitlement, notice period, and approving role.",
        );
      const responsePromise = page.waitForResponse(
        (response) =>
          response.url().endsWith("/api/v1/knowledge/ask") &&
          response.request().method() === "POST",
        { timeout: 210_000 },
      );
      await page
        .getByRole("button", { name: "Send question", exact: true })
        .click();
      const response = await responsePromise;
      expect(response.ok()).toBe(true);
      const result = (await response.json()) as {
        refused: boolean;
        citations: unknown[];
        generationMode: string;
      };
      expect(result.refused).toBe(false);
      expect(result.generationMode).toBe("local-model");
      expect(result.citations.length).toBeGreaterThan(0);
      await expect(
        page.locator(".knowledge-answer-content").first(),
      ).toBeVisible();
    }
  }

  // A reload must reconstruct the earlier answer from the authenticated history API.
  await page.reload();
  await page
    .locator(".knowledge-history")
    .getByRole("button", { name: question, exact: true })
    .click();
  await expect(page.locator(".knowledge-answer-content").first()).toContainText(
    answer.answer,
  );

  // Exercise the real Arabic route using the same login and API. Only presentation
  // preferences are changed; neither auth nor responses are injected.
  await page.evaluate(() => {
    localStorage.setItem("GhaylAI.dashboard.lng", "ar-OM");
    localStorage.setItem("GhaylAI.theme", "dark");
  });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/");
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.locator("html")).toHaveClass(/dark/);
  await expect(
    page.getByRole("heading", { name: "العمل الجيد يبدأ بإجابة موثوقة." }),
  ).toBeVisible();
  expect(
    await page.evaluate(
      () => window.document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await screenshot(page, info, "05-arabic-mobile-dark");
  await page.goto("/knowledge/library");
  await page
    .locator(".knowledge-collection")
    .filter({ hasText: collectionName })
    .click();
  await page.getByRole("button", { name: "إضافة مستند", exact: true }).click();
  await expect(
    page.getByRole("button", { name: "اختر ملفًا", exact: true }),
  ).toBeVisible();
  expect(
    await page.evaluate(
      () => window.document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true);
  await screenshot(page, info, "06-arabic-document-upload");
  await page.keyboard.press("Escape");

  // Delete the real source and verify the saved answer is redacted on re-read.
  await page.evaluate(() => {
    localStorage.setItem("GhaylAI.dashboard.lng", "en-US");
    localStorage.setItem("GhaylAI.theme", "light");
  });
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.goto("/knowledge/library");
  await page
    .locator(".knowledge-collection")
    .filter({ hasText: collectionName })
    .click();
  const row = page
    .locator(".knowledge-document")
    .filter({ hasText: documentTitle });
  await row
    .getByRole("button", { name: "Delete document", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Delete", exact: true })
    .click();
  await expect(
    page.getByRole("button", { name: documentTitle, exact: true }),
  ).toHaveCount(0);
  await page.goto("/");
  await page
    .locator(".knowledge-history")
    .getByRole("button", { name: question, exact: true })
    .click();
  await expect(
    page.getByText(
      "This earlier answer is hidden because access to its sources has changed.",
      { exact: true },
    ),
  ).toBeVisible();
  await expect(page.locator(".knowledge-answer-content")).toHaveCount(0);
  await screenshot(page, info, "07-history-source-revoked");

  await page.goto("/knowledge/library");
  await page
    .locator(".knowledge-collection")
    .filter({ hasText: collectionName })
    .click();
  await page
    .getByRole("button", { name: "Collection settings", exact: true })
    .click();
  await page
    .getByRole("button", { name: "Delete collection", exact: true })
    .click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Delete", exact: true })
    .click();
  await expect(
    page.locator(".knowledge-collection").filter({ hasText: collectionName }),
  ).toHaveCount(0);
  expect(failures).toEqual([]);
  } finally {
    if (cleanup) {
      const removed = await request.delete(cleanup.url, { headers: cleanup.headers, maxRedirects: 0 });
      expect([204, 404]).toContain(removed.status());
    }
  }
});
