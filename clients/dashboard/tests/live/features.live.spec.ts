import { test, expect, type Page, type TestInfo } from "@playwright/test";
import { resolve } from "node:path";

// All browser requests reach the real local API. Fixtures are synthetic/licensed;
// the owned collection is removed even if a later assertion fails.
async function capture(page: Page, info: TestInfo, name: string) {
  const path = info.outputPath(`${name}.png`);
  await page.screenshot({ path, fullPage: true, animations: "disabled" });
  await info.attach(name, { path, contentType: "image/png" });
}

async function selectLanguage(page: Page, label: string) {
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: /^(Open profile menu|فتح قائمة الملف الشخصي)$/ }).click();
  const [saved] = await Promise.all([
    page.waitForResponse((response) => new URL(response.url()).pathname === "/api/v1/identity/profile"
      && response.request().method() === "PUT"),
    page.getByRole("menuitem", { name: label, exact: true }).click(),
  ]);
  expect(saved.ok()).toBe(true);
  await page.keyboard.press("Escape");
}

test("feature: real OCR correction and local recording transcription through the dashboard", async ({ page, request }, info) => {
  test.skip(process.env.GHAYL_AI_E2E_FEATURES !== "true", "Enable the isolated local feature services before running this journey.");
  const email = process.env.GHAYL_AI_E2E_EMAIL;
  const password = process.env.GHAYL_AI_E2E_PASSWORD;
  const fixture = process.env.GHAYL_AI_E2E_MEETING_FIXTURE;
  if (!email || !password || !fixture) throw new Error("Feature UI checks require test credentials and the pinned recording fixture path.");
  const tenant = process.env.GHAYL_AI_E2E_TENANT ?? "acme";
  const collectionName = `Feature verification ${Date.now().toString(36)}`;
  const documentTitle = "Reviewed records policy";
  const correctedText = "مدة الاحتفاظ بالسجلات سبع سنوات. تمت مراجعة النص على الصورة الأصلية.";
  const errors: string[] = [];
  page.on("pageerror", (error) => errors.push(error.message));
  let cleanup: { url: string; headers: Record<string, string> } | undefined;
  let restoreEnglish = false;

  try {
    await page.goto("/login");
    await page.evaluate(() => {
      localStorage.setItem("GhaylAI.dashboard.lng", "en-US");
      localStorage.setItem("GhaylAI.theme", "light");
    });
    await page.reload();
    await page.locator("#tenant").fill(tenant);
    await page.locator("#email").fill(email);
    await page.locator("#password").fill(password);
    await page.getByRole("button", { name: "Sign in", exact: true }).click();
    await expect(page.locator(".knowledge-workspace")).toBeVisible({ timeout: 60_000 });

    await page.goto("/knowledge/library");
    await page.getByRole("button", { name: "New collection", exact: true }).first().click();
    await page.getByLabel("Collection name", { exact: true }).fill(collectionName);
    const creation = page.waitForResponse((response) => response.url().endsWith("/api/v1/knowledge/collections") && response.request().method() === "POST");
    await page.getByRole("button", { name: "Create collection", exact: true }).click();
    const created = await creation;
    expect(created.status()).toBe(200);
    const collection = await created.json() as { id: string; visibility: string };
    const headers = await created.request().allHeaders();
    cleanup = { url: `${created.url()}/${collection.id}`, headers: { authorization: headers.authorization, tenant } };
    expect(collection.visibility).toBe("private");
    await expect(page.getByRole("heading", { name: collectionName, exact: true })).toBeVisible();

    await page.getByRole("button", { name: "Add document", exact: true }).click();
    await page.getByLabel("Document title", { exact: true }).fill(documentTitle);
    await page.locator("#knowledge-file").setInputFiles(resolve(process.cwd(), "../../src/Tests/Knowledge.Tests/Fixtures/Ocr/arabic.png"));
    const upload = page.waitForResponse((response) => response.url().endsWith(`/knowledge/collections/${collection.id}/documents/upload`) && response.request().method() === "POST", { timeout: 150_000 });
    await page.getByRole("button", { name: "Add to knowledge", exact: true }).click();
    const uploaded = await upload;
    expect(uploaded.status()).toBe(200);
    const document = await uploaded.json() as { id: string; version: number };
    expect(document.version).toBe(1);
    await page.getByRole("button", { name: documentTitle, exact: true }).click();
    await expect(page.getByRole("dialog")).toContainText("الاحتفاظ");
    await expect(page.getByRole("dialog")).toContainText("سبع");
    await expect(page.getByRole("dialog")).toContainText("This source contains text read from an image.");
    await capture(page, info, "feature-01-actual-arabic-ocr");
    await page.keyboard.press("Escape");

    await page.locator(".knowledge-document").filter({ hasText: documentTitle }).getByRole("button", { name: "Save a new version", exact: true }).click();
    const dialog = page.getByRole("dialog");
    await dialog.getByRole("button", { name: "Paste text", exact: true }).click();
    await dialog.getByRole("button", { name: "Load text to correct", exact: true }).click();
    await expect(dialog.getByLabel("Document text", { exact: true })).toHaveValue(/سبع/);
    await dialog.getByLabel("Document text", { exact: true }).fill(correctedText);
    const replacement = page.waitForResponse((response) => response.url().endsWith(`/knowledge/collections/${collection.id}/documents/text`) && response.request().method() === "POST");
    await dialog.getByRole("button", { name: "Save a new version", exact: true }).click();
    const replaced = await replacement;
    expect(replaced.status()).toBe(200);
    expect(replaced.request().postDataJSON()).toMatchObject({ documentId: document.id, expectedVersion: 1 });
    expect(await replaced.json()).toMatchObject({ id: document.id, version: 2 });
    await expect(dialog).toHaveCount(0);
    await page.getByRole("button", { name: documentTitle, exact: true }).click();
    await expect(page.getByRole("dialog")).toContainText(correctedText);
    await page.keyboard.press("Escape");

    await page.goto("/meetings");
    await expect(page.locator(".meetings-status")).toContainText("Transcription ready", { timeout: 60_000 });
    await page.locator("#meeting-collection").selectOption(collection.id);
    await page.getByLabel("Recording title", { exact: true }).fill("Pinned English speech fixture");
    await page.locator("#meeting-language").selectOption("en");
    await page.getByLabel("Choose an audio recording", { exact: true }).setInputFiles(fixture);
    const transcription = page.waitForResponse((response) => response.url().endsWith(`/knowledge/collections/${collection.id}/meetings/transcribe`) && response.request().method() === "POST", { timeout: 240_000 });
    await page.getByRole("button", { name: "Transcribe and save", exact: true }).click();
    const transcribed = await transcription;
    expect(transcribed.status()).toBe(200);
    const meeting = await transcribed.json() as { document: { collectionId: string }; segments: unknown[] };
    expect(meeting.document.collectionId).toBe(collection.id);
    expect(meeting.segments.length).toBeGreaterThan(0);
    await expect(page.getByTestId("meeting-transcript")).toContainText("country", { timeout: 60_000 });
    if (process.env.GHAYL_AI_E2E_EXPECT_GENERATION === "off") {
      await expect(page.getByRole("button", { name: "Summarize meeting", exact: true })).toBeDisabled();
    }
    await capture(page, info, "feature-02-actual-saved-transcript");
    // Use the real controls without reloading: the saved transcript stays open.
    await page.getByRole("button", { name: "Open profile menu", exact: true }).click();
    await page.getByRole("menuitem", { name: "Dark", exact: true }).click();
    restoreEnglish = true;
    await selectLanguage(page, "العربية (عُمان)");
    await page.setViewportSize({ width: 390, height: 844 });
    await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
    await expect(page.locator("html")).toHaveClass(/dark/);
    await expect(page.getByRole("heading", { name: "من الحوار إلى المعرفة", exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Pinned English speech fixture", exact: true })).toBeVisible();
    await expect(page.getByTestId("meeting-transcript")).toContainText("country");
    expect(await page.evaluate(() => window.document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    await page.getByTestId("meeting-transcript").scrollIntoViewIfNeeded();
    await capture(page, info, "feature-03-live-arabic-mobile-saved-transcript");
    expect(errors).toEqual([]);
  } finally {
    try {
      // The language control persists to the demo profile; leave later journeys in English.
      if (restoreEnglish) await selectLanguage(page, "English (US)");
    } finally {
      if (cleanup) {
        const removed = await request.delete(cleanup.url, { headers: cleanup.headers, maxRedirects: 0 });
        expect([204, 404]).toContain(removed.status());
      }
    }
  }
});
