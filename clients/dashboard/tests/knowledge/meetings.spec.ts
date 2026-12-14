import { test, expect, type Page } from "@playwright/test";
import { installShellMocks, SHELL_PERMISSIONS } from "../helpers/shell-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { mockJsonResponse } from "../helpers/api-mocks";

const collection = { id: "collection-1", name: "Team meetings", description: "", visibility: "private", ownerId: TEST_USER.sub, allowedUserIds: [], canManage: true, documentCount: 1, revision: 1 };
const document = { id: "transcript-1", collectionId: collection.id, title: "Operations meeting", fileName: "operations.transcript.md", contentType: "text/markdown", version: 1, status: "ready", chunkCount: 1, createdOnUtc: "2026-12-05T08:00:00Z" };
const source = { ...document, sections: [{ chunkId: "segment-1", text: "The team agreed to review the delivery plan on Monday.", pageNumber: null, section: "00:00:02 – 00:00:07", ordinal: 0 }] };
const savedVersion = "**/api/v1/knowledge/documents/transcript-1?version=1";
const status = { enabled: true, available: true, engine: "whisper.cpp", model: "local-base", ffmpegAvailable: true, languages: ["ar", "en", "auto"], supportedFormats: ["wav", "mp3"], maxUploadBytes: 10485760, maxDurationSeconds: 1800, processingTimeoutSeconds: 720, limitations: [], unavailableReasons: [] };
const answerStatus = { retrievalMode: "semantic", generationProvider: "OpenAICompatible", model: "local", modelAvailable: true, embeddingModel: "local-e5", embeddingAvailable: true, supportedFormats: ["txt", "md", "docx", "pdf"], maxUploadBytes: 8388608, limitations: [] };

async function setup(page: Page, locale = "en-US") {
  await seedAuthedSession(page, TEST_USER);
  await page.addInitScript((language) => localStorage.setItem("GhaylAI.dashboard.lng", language), locale);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", [...SHELL_PERMISSIONS, "Permissions.Knowledge.Read", "Permissions.Knowledge.Manage", "Permissions.Knowledge.Ask"]);
  await mockJsonResponse(page, "**/api/v1/knowledge/meetings/status", status);
  await mockJsonResponse(page, "**/api/v1/knowledge/status", answerStatus);
  await mockJsonResponse(page, "**/api/v1/knowledge/collections", [collection]);
  await mockJsonResponse(page, "**/api/v1/knowledge/collections/collection-1/documents", [document]);
  await mockJsonResponse(page, savedVersion, source);
  await mockJsonResponse(page, "**/api/v1/knowledge/conversations", []);
}

async function upload(page: Page, arabic = false) {
  await page.getByLabel(arabic ? "اختر تسجيلًا صوتيًا" : "Choose an audio recording", { exact: true }).setInputFiles({ name: "operations.wav", mimeType: "audio/wav", buffer: Buffer.from("RIFF synthetic UI contract fixture") });
  await page.getByLabel(arabic ? "عنوان التسجيل" : "Recording title", { exact: true }).fill("Operations meeting");
  await page.getByRole("button", { name: arabic ? "تفريغ التسجيل وحفظه" : "Transcribe and save", exact: true }).click();
}

test("uploads with the authenticated tenant and renders the freshly authorized source", async ({ page }) => {
  await setup(page);
  let observed = false;
  await page.route("**/api/v1/knowledge/collections/collection-1/meetings/transcribe", async (route) => {
    expect(route.request().headers().authorization).toMatch(/^Bearer /);
    expect(route.request().headers().tenant).toBe("acme");
    expect(route.request().headers()["content-type"]).toContain("multipart/form-data");
    expect(route.request().postData()).toContain('name="language"');
    observed = true;
    return route.fulfill({ json: { document, language: "en", durationSeconds: 7, segments: [{ startSeconds: 2, endSeconds: 7, text: "STALE_MUTATION_TEXT_MUST_NOT_RENDER" }], engine: "whisper.cpp", model: "local-base" } });
  });
  await page.goto("/meetings");
  await upload(page);
  await expect(page.getByTestId("meeting-transcript")).toContainText(source.sections[0].text);
  await expect(page.getByText("STALE_MUTATION_TEXT_MUST_NOT_RENDER")).toHaveCount(0);
  expect(observed).toBe(true);
  await page.getByRole("button", { name: "Summarize meeting", exact: true }).click();
  await expect(page).toHaveURL(/collection=collection-1.*document=transcript-1.*task=summarize/);
  await expect(page.getByLabel("Your question", { exact: true })).toHaveValue(/Summarize the selected document/);
  await expect(page.locator("#chat-collection")).toHaveValue("collection-1");
});

test("requires an explicit choice for each Arabic recording sent for translation", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/knowledge/meetings/status", { ...status, englishTranslationAvailable: true });
  await page.goto("/meetings");
  await page.locator("#meeting-language").selectOption("ar");
  const input = page.getByLabel("Choose an audio recording", { exact: true });
  const consent = page.getByRole("checkbox", { name: /Translate this recording locally/ });
  await input.setInputFiles({ name: "first.wav", mimeType: "audio/wav", buffer: Buffer.from("synthetic first") });
  await expect(consent).not.toBeChecked();
  await consent.check();
  await input.setInputFiles({ name: "second.wav", mimeType: "audio/wav", buffer: Buffer.from("synthetic second") });
  await expect(consent).not.toBeChecked();
  await consent.check();
  await page.getByLabel("Recording title", { exact: true }).fill("Translated meeting");
  const observed = page.waitForRequest(request => request.method() === "POST" && new URL(request.url()).searchParams.get("translateTo") === "en");
  await page.route("**/meetings/transcribe?translateTo=en", route => route.fulfill({ json: {
    document, language: "ar", translationTarget: "en", durationSeconds: 7, segments: [source.sections[0]], engine: "whisper.cpp", model: "local-base",
  } }));
  await page.getByRole("button", { name: "Translate and save", exact: true }).click();
  expect((await observed).postData()).toContain('name="language"');
  await expect(consent).not.toBeChecked();
  await expect(page.getByTestId("meeting-transcript")).toBeVisible();
});

test("never reroutes a chosen recording on collection or capability refresh", async ({ page }) => {
  await setup(page);
  let translationEnabled = true;
  let available = [collection, { ...collection, id: "collection-b", name: "Second collection" }];
  await page.route("**/api/v1/knowledge/collections", route => route.fulfill({ json: available }));
  await page.route("**/api/v1/knowledge/meetings/status", route => route.fulfill({ json: { ...status, englishTranslationAvailable: translationEnabled } }));
  const posts: URL[] = [];
  await page.route("**/meetings/transcribe*", route => { posts.push(new URL(route.request().url())); return route.fulfill({ status: 400, json: {} }); });
  await page.goto("/meetings");
  await expect(page.locator("#meeting-collection")).toHaveValue(collection.id);
  await page.locator("#meeting-language").selectOption("ar");
  await page.getByLabel("Recording title", { exact: true }).fill("Chosen recording");
  await page.getByLabel("Choose an audio recording", { exact: true }).setInputFiles({ name: "chosen.wav", mimeType: "audio/wav", buffer: Buffer.from("synthetic fixture") });
  const consent = page.getByRole("checkbox", { name: /Translate this recording locally/ });
  const submit = page.getByRole("button", { name: "Translate and save", exact: true });
  const refresh = page.getByRole("button", { name: "Refresh", exact: true });
  await consent.check();
  available = available.slice(1);
  await refresh.click();
  await expect(page.locator("#meeting-collection")).toHaveValue("");
  await expect(submit).toBeDisabled();
  await page.locator("#meeting-collection").selectOption("collection-b");
  await expect(consent).not.toBeChecked();
  await expect(submit).toBeDisabled();
  await consent.check();
  translationEnabled = false;
  await refresh.click();
  await expect(consent).toHaveCount(0);
  await expect(submit).toBeDisabled();
  translationEnabled = true;
  await refresh.click();
  await expect(consent).not.toBeChecked();
  await expect(submit).toBeDisabled();
  expect(posts).toHaveLength(0);
  await consent.check();
  await submit.click();
  await expect.poll(() => posts.length).toBe(1);
  expect(posts[0].pathname).toContain("/collections/collection-b/meetings/transcribe");
  expect(posts[0].searchParams.get("translateTo")).toBe("en");
});

test("hides a saved transcript when a fresh source check loses access", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/knowledge/collections/collection-1/meetings/transcribe", { document, language: "en", durationSeconds: 7, segments: [{ startSeconds: 2, endSeconds: 7, text: source.sections[0].text }], engine: "whisper.cpp", model: "local-base" });
  await page.goto("/meetings");
  await upload(page);
  await expect(page.getByTestId("meeting-transcript")).toBeVisible();
  await page.route(savedVersion, (route) => route.fulfill({ status: 404, json: { title: "Not found", status: 404 } }));
  await page.getByRole("button", { name: "Refresh", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText("no longer accessible");
  await expect(page.getByTestId("meeting-transcript")).toHaveCount(0);
  await expect(page.getByText(source.sections[0].text, { exact: true })).toHaveCount(0);
});

for (const language of ["en-US", "ar-OM"]) {
  test("reviews matching passages in context without calling the answer model – " + language, async ({ page }) => {
    const ar = language === "ar-OM";
    if (ar) await page.setViewportSize({ width: 360, height: 800 });
    await setup(page, language);
    await mockJsonResponse(page, "**/api/v1/knowledge/status", { ...answerStatus, modelAvailable: false });
    await mockJsonResponse(page, "**/meetings/transcribe", { document, durationSeconds: 80, segments: [] });
    const texts = ["Review the draft inventory.", "First count.", "إِعْـدَاد قائمة الجرد", "Second count.", "Inventory assigned to Amal."];
    const sections = texts.map((text, i) => ({ ...source.sections[0], chunkId: String(i), text, ordinal: i,
      section: "00:01:1" + i + ".000 – 00:01:1" + i + ".900" }));
    let sourceReads = 0;
    await page.route(savedVersion, route => { sourceReads++; return route.fulfill({ json: { ...source, sections } }); });
    await page.goto("/meetings");
    await upload(page, ar);
    const input = page.getByRole("searchbox", { name: ar ? "ابحث بكلمات أو بتوقيت" : "Find words or a timestamp" });
    const rows = page.getByTestId("meeting-transcript").getByRole("article");
    const active = page.locator('article[aria-current="true"]');
    await expect(rows).toHaveCount(5);
    const sent: string[] = [];
    page.on("request", request => sent.push(request.url() + request.postData()));
    await input.fill("inventory");
    await expect(active).toContainText(texts[0]);
    await expect(rows).toHaveCount(2);
    await expect(rows.last()).toContainText(texts[1]);
    await input.press("Shift+Enter");
    await expect(active).toContainText(texts[4]);
    await input.press("Enter");
    await expect(active).toContainText(texts[0]);
    await page.getByRole("button", { name: ar ? "المقطع المطابق التالي" : "Next matching passage" }).click();
    await expect(active).toContainText(texts[4]);
    await page.getByRole("button", { name: ar ? "المقطع المطابق السابق" : "Previous matching passage" }).click();
    await expect(active).toContainText(texts[0]);
    await input.fill("الجرد ٠١:١٢ اعداد");
    await expect(active).toContainText(texts[2]);
    await expect(rows).toHaveCount(3);
    await expect(rows.first()).toContainText(texts[1]);
    await expect(rows.last()).toContainText(texts[3]);
    await input.fill("۰۱:۱۴ AMAL");
    await expect(active).toContainText(texts[4]);
    await input.fill("literal.*[private]");
    await expect(page.getByText(ar ? /لا توجد مقاطع مطابقة/ : /No passages match/)).toBeVisible();
    await expect(rows).toHaveCount(0);
    await input.press("Escape");
    await expect(input).toHaveValue("");
    await expect(rows).toHaveCount(5);
    await input.fill("review");
    await page.getByRole("button", { name: ar ? "مسح البحث" : "Clear search", exact: true }).click();
    await expect(input).toBeFocused();
    await expect(rows).toHaveCount(5);
    await input.press("Tab");
    await expect(page.getByTestId("meeting-transcript")).toBeFocused();
    expect(sourceReads).toBe(1);
    expect(sent.filter(item => /knowledge|literal|inventory/i.test(item))).toEqual([]);
    expect(await page.evaluate(() => window.document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
  });
}

for (const mismatch of [{ version: 2 }, { collectionId: "other" }, { id: "unrelated" }]) {
  test("withdraws the reader and actions on a changed " + Object.keys(mismatch)[0], async ({ page }) => {
    await setup(page);
    await mockJsonResponse(page, "**/meetings/transcribe", { document, durationSeconds: 7, segments: [{}] });
    await page.goto("/meetings");
    await upload(page);
    const input = page.getByRole("searchbox", { name: "Find words or a timestamp" });
    await input.fill("Monday");
    await expect(page.locator('article[aria-current="true"]')).toContainText("Monday");
    await mockJsonResponse(page, savedVersion, { ...source, ...mismatch, title: "WRONG_DOCUMENT" });
    await page.getByRole("button", { name: "Refresh", exact: true }).click();
    await expect(page.getByRole("alert")).toContainText("no longer accessible");
    await expect(input).toHaveCount(0);
    await expect(page.getByText("WRONG_DOCUMENT")).toHaveCount(0);
    await expect(page.getByTestId("meeting-transcript")).toHaveCount(0);
    await expect(page.getByRole("button", { name: "Summarize meeting" })).toHaveCount(0);
  });
}

test("does not submit an unsupported recording format", async ({ page }) => {
  await setup(page);
  let posts = 0;
  await page.route("**/api/v1/knowledge/collections/collection-1/meetings/transcribe", (route) => { posts++; return route.fulfill({ status: 500 }); });
  await page.goto("/meetings");
  await page.getByLabel("Choose an audio recording", { exact: true }).setInputFiles({ name: "program.exe", mimeType: "application/octet-stream", buffer: Buffer.from("test") });
  await page.getByRole("button", { name: "Transcribe and save", exact: true }).click();
  await expect(page.getByRole("alert")).toContainText("audio format is not supported");
  expect(posts).toBe(0);
});

test("keeps transcription available when only the answer model is offline", async ({ page }) => {
  await setup(page);
  await mockJsonResponse(page, "**/api/v1/knowledge/status", { ...answerStatus, modelAvailable: false });
  await mockJsonResponse(page, "**/api/v1/knowledge/collections/collection-1/meetings/transcribe", { document, language: "en", durationSeconds: 7, segments: [{ startSeconds: 2, endSeconds: 7, text: source.sections[0].text }], engine: "whisper.cpp", model: "local-base" });
  await page.goto("/meetings");
  await upload(page);
  await expect(page.getByTestId("meeting-transcript")).toBeVisible();
  await expect(page.getByRole("button", { name: "Summarize meeting", exact: true })).toBeDisabled();
  await expect(page.getByText("The transcript is ready. Start the local answer model to create a summary or extract action items.", { exact: true })).toBeVisible();
});

test("shows the Arabic mobile setup state without overflow or enabled upload", async ({ page }) => {
  await setup(page, "ar-OM");
  await mockJsonResponse(page, "**/api/v1/knowledge/meetings/status", { ...status, available: false, unavailableReasons: ["model_missing"] });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/meetings");
  await expect(page.getByRole("heading", { name: "من الحوار إلى المعرفة", exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: "تفريغ التسجيل وحفظه", exact: true })).toBeDisabled();
  await expect(page.getByText("تحتاج خدمة التفريغ المحلي إلى الإعداد", { exact: true })).toBeVisible();
  expect(await page.evaluate(() => window.document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
  await page.screenshot({ path: "test-results/ghayl-ai-meetings-ar-mobile.png", fullPage: true });
});
