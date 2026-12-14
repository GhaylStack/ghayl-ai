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
          const panel = page.locator(".proof-slide:visible");
          await expect(panel.locator("mark")).toHaveText(lang === "ar" ? "سبع سنوات" : "seven years");
          await page.locator(".proof input:checked").press(lang === "ar" ? "ArrowLeft" : "ArrowRight");
          await expect(panel.locator("mark")).toHaveText(lang === "ar" ? "ثماني سنوات" : "eight years");
          await expect(panel.locator("bdi")).toHaveText("v2");
          await page.locator(".proof label").last().click();
          await expect(panel.locator("mark")).toHaveCount(0);
          await expect(panel.locator("a")).toHaveAttribute("href", "demo/#approval");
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
