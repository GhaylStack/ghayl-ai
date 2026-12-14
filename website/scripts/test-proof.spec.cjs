// Exercise the generated pages at their project paths, with no network access.
const fs = require("node:fs");
const path = require("node:path");
const { test, expect } = require(require.resolve("playwright/test", {
  paths: [path.resolve(__dirname, "../../clients/dashboard")],
}));
const root = path.resolve(__dirname, "..");
const base = "https://sample.invalid/ghayl-ai/";

test.beforeEach(async ({ page }) => {
  await page.route("**/*", route => {
    const url = new URL(route.request().url());
    if (!url.href.startsWith(base)) return route.abort();
    const name = url.pathname.slice("/ghayl-ai/".length) + (url.pathname.endsWith("/") ? "index.html" : "");
    const file = path.resolve(root, name);
    if (!file.startsWith(root + path.sep) || !fs.existsSync(file)) return route.fulfill({ status: 404 });
    return route.fulfill({ path: file });
  });
});

for (const lang of ["ar", "en"]) {
  test(lang + " pauses document transitions and responds to device settings", async ({ page }) => {
    await page.emulateMedia({ reducedMotion: "no-preference" });
    await page.goto(base + lang + "/");
    await page.locator("#proof-change").click();
    const bar = page.locator(".period-track i").last();
    await expect(bar).toHaveCSS("animation-name", "compare-length");
    await page.locator(".lab-tape").scrollIntoViewIfNeeded();
    await expect(page.locator(".lab-wave button").first()).toHaveCSS("animation-name", "waveform-hit");
    const pause = page.locator("[data-tech-motion]");
    await pause.click();
    await expect(bar).toHaveCSS("animation-name", "none");
    await expect(page.locator(".lab-wave button").first()).toHaveCSS("animation-name", "none");
    await pause.click();
    await expect(bar).toHaveCSS("animation-name", "compare-length");
    await page.emulateMedia({ reducedMotion: "reduce" });
    await expect(bar).toHaveCSS("animation-name", "none");
    await expect(pause).toBeDisabled();
  });
  for (const javaScriptEnabled of [false, true]) {
    test.describe(lang + " scripts=" + javaScriptEnabled, () => {
      test.use({ javaScriptEnabled, reducedMotion: "reduce", serviceWorkers: "block" });
      for (const width of [320, 390, 851, 1440]) {
        test("read each sample at " + width, async ({ page }) => {
          const errors = [];
          page.on("pageerror", error => errors.push(error.message));
          page.on("response", response => {
            if (response.status() >= 400) errors.push(response.url());
          });
          await page.setViewportSize({ width, height: 900 });
          await page.emulateMedia({ colorScheme: width === 320 || width === 1440 ? "dark" : "light" });
          await page.goto(base + lang + "/");
          await page.evaluate(() => document.fonts.ready);
          await expect(page.locator("html")).toHaveAttribute("dir", lang === "ar" ? "rtl" : "ltr");
          await expect(page.locator(".site-nav a")).toHaveCount(7);
          await expect(page.locator(".hero .status-dot")).toBeVisible();
          await expect(page.locator(".hero .actions > .btn")).toHaveCount(2);
          await expect(page.locator(".hero .btn-primary")).toHaveAttribute("href", "demo/");
          await expect(page.locator(".hero .actions > .btn").last()).toHaveAttribute("href", "../docs/" + lang + "/quickstart/");
          await expect(page.locator(".technologies img")).toHaveCount(8);
          const actions = await page.locator(".hero .actions").boundingBox();
          const resources = await page.locator(".hero .support").boundingBox();
          expect(resources.y).toBeGreaterThanOrEqual(actions.y + actions.height);
          if (width < 620) expect(resources.y).toBeLessThan((await page.locator(".proof").boundingBox()).y);
          await expect(page.locator(".hero-archive a").first()).toHaveAttribute("href", /\/download\/v1\.0\.0\/ghayl-ai-1\.0\.0\.tar\.gz$/);
          await expect(page.locator(".hero-archive a").last()).toHaveAttribute("href", /\/SHA256SUMS$/);
          await page.locator("#proof-change").press("Enter");
          await expect(page.locator(".periods")).toBeVisible();
          if (javaScriptEnabled) {
            const years = page.locator("#proof-years");
            const result = page.locator(".period-control output");
            await expect(result).toContainText(lang === "ar" ? "بقيت سنة" : "one year left");
            await years.press("ArrowLeft");
            await expect(result).toContainText(lang === "ar" ? "لم تكتمل" : "require retention");
            await years.press("End");
            await expect(result).toContainText(lang === "ar" ? "اكتملت المدّتان" : "Both periods have ended");
            await expect(page.locator("#year-value")).toHaveText("9");
            await expect(page.locator(".period-track i").first()).toHaveCSS("animation-name", "none");
          } else {
            await expect(page.locator(".period-static")).toBeVisible();
            await expect(page.locator("#proof-years")).toBeHidden();
          }
          await page.locator("#proof-change").press("Enter");
          const panel = page.locator(".proof-slide:visible");
          await expect(panel.locator("mark")).toHaveText(lang === "ar" ? "سبع سنوات" : "seven years");
          await page.locator(".proof input:checked").press(lang === "ar" ? "ArrowLeft" : "ArrowRight");
          await expect(panel.locator("mark")).toHaveText(lang === "ar" ? "ثماني سنوات" : "eight years");
          await expect(panel.locator("bdi")).toHaveText("v2");
          await page.locator(".proof label").last().click();
          await expect(panel.locator("mark")).toHaveCount(0);
          await expect(panel.locator("a")).toHaveAttribute("href", "demo/#approval");
          const lab = page.locator("#transcript");
          await page.locator('.shortcuts a[href="#transcript"]').click();
          await expect(lab.locator('a[href="demo/#minutes"]')).toBeVisible();
          await expect(lab.locator("blockquote:visible")).toHaveCount(javaScriptEnabled ? 1 : 5);
          await expect(lab.locator("#cue-3")).toContainText(lang === "ar" ? "الخميس" : "Thursday");
          const field = lab.locator("#sample-find");
          if (javaScriptEnabled) {
            const cues = lab.locator(".lab-wave button");
            await cues.first().click();
            await expect(lab.locator("#cue-0")).toBeVisible();
            await cues.first().press("ArrowRight");
            await expect(cues.nth(1)).toBeFocused();
            await expect(lab.locator("#cue-1")).toBeVisible();
            const wave = await lab.locator(".lab-wave").boundingBox();
            await page.mouse.move(wave.x + 5, wave.y + 20);
            await page.mouse.down();
            await page.mouse.move(wave.x + wave.width - 6, wave.y + 20, {steps:10});
            await page.mouse.up();
            await expect(lab.locator("#cue-4")).toBeVisible();
            await lab.locator(".lab-keywords button").first().click();
            await expect(lab.locator("#cue-2")).toBeVisible();
            await expect(lab.locator(".lab-wave button:enabled")).toHaveCount(2);
            await lab.locator("[data-forward]").click();
            await expect(lab.locator("#cue-3")).toBeVisible();
            await expect(cues.nth(3)).toHaveAttribute("aria-pressed", "true");
            await field.press("Enter");
            await expect(lab.locator("#cue-2")).toBeVisible();
            await field.press("Shift+Enter");
            await expect(lab.locator("#cue-3")).toBeVisible();
            await field.fill(lang === "ar" ? "مسودة ٠١:١٤" : "DRAFT 01:14");
            await expect(lab.locator(".lab-wave button:enabled")).toHaveCount(1);
            await expect(lab.locator("[data-forward]")).toBeDisabled();
            await field.fill("absent.*[terms]");
            await expect(lab.locator(".lab-quotes p")).toBeVisible();
            await expect(lab.locator("blockquote:visible")).toHaveCount(0);
            await field.press("Escape");
            await expect(field).toHaveValue("");
            await expect(lab.locator(".lab-wave button:enabled")).toHaveCount(5);
            await lab.locator("[data-back]").click();
            await expect(lab.locator("#cue-4")).toBeVisible();
            expect(page.url()).toBe(base + lang + "/#transcript");
          } else {
            await expect(field).toBeHidden();
            await expect(lab.locator(".lab-wave")).toBeHidden();
          }
          expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(1);
          await panel.locator("a").click();
          await expect(page).toHaveURL(base + lang + "/demo/#approval");
          await expect(page.locator("#approval")).toBeVisible();
          expect(errors).toEqual([]);
        });
      }
    });
  }
}
