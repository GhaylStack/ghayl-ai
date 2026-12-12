import { expect, test } from "@playwright/test";

// Verify actual rendered styles (not only class strings). Public auth must not
// gain a language picker. Language remains a preference selected after login.
async function configure(page: import("@playwright/test").Page) {
  await page.route("**/config.json", (route) => route.fulfill({
    json: { apiBase: "", defaultTenant: "root", demoMode: true },
  }));
  // Exercise the historical inline --font-sans override with a non-default selection.
  await page.addInitScript(() => localStorage.setItem("GhaylAI.font", "outfit"));
}

for (const locale of ["ar-OM", "en-US", "pt-BR"] as const) {
  test(`${locale}: centered login uses the shared type scale without a language picker`, async ({ page }) => {
    await configure(page);
    await page.setViewportSize({ width: 1440, height: 720 });
    await page.goto(`/login?culture=${locale}`);
    const shell = page.locator(".ghayl-auth-shell");
    const card = page.locator(".ghayl-auth-card");
    const heading = card.getByRole("heading", { level: 1 });
    await expect(heading).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("lang", locale);
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar-OM" ? "rtl" : "ltr");
    await expect(heading).toHaveCSS("font-size", "22px");
    await expect(card).toHaveCSS("width", "420px");
    for (const id of ["tenant", "email", "password"]) {
      await expect(page.locator(`#${id}`)).toHaveCSS("height", "44px");
      await expect(page.locator(`#${id}`)).toHaveCSS("font-size", "14px");
    }
    await expect(shell.getByRole("button", { name: /^(Language|اللغة|Idioma)$/i })).toHaveCount(0);
    await expect(shell.getByRole("combobox", { name: /Language|اللغة|Idioma/i })).toHaveCount(0);
    if (locale === "ar-OM") {
      // Loading explicitly catches missing or corrupt local font assets.
      const loaded = await page.evaluate(async () => {
        const faces = await document.fonts.load('500 14px Tajawal', 'العربية');
        return faces.some(face => face.status === "loaded" && face.family.includes("Tajawal"));
      });
      expect(loaded).toBe(true);
      await expect(page.locator("html")).toHaveCSS("font-family", /^Tajawal|^"Tajawal"/);
      await expect(shell).toHaveCSS("font-family", /^Tajawal|^"Tajawal"/);
      await expect(card.locator('label[for="tenant"]')).toHaveCSS("font-size", "12.5px");
    } else {
      await expect(shell).toHaveCSS("font-family", /^Figtree|^"Figtree"/);
    }
    await page.evaluate(() => document.fonts.ready);
    // On ordinary desktop viewports the complete default form fits without vertical scrolling.
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollHeight - innerHeight)).toBeLessThanOrEqual(2);
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(2);
  });
}

test("Arabic login remains accessible on a short phone viewport", async ({ page }) => {
  await configure(page);
  await page.setViewportSize({ width: 390, height: 500 });
  await page.goto("/login?culture=ar-OM");
  const submit = page.locator('form button[type="submit"]');
  await expect(submit).toBeVisible();
  await submit.scrollIntoViewIfNeeded();
  await expect(submit).toBeInViewport();
  await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(2);
});

test("Latin appearance selection survives Arabic and remains active in LTR", async ({ page }) => {
  await configure(page);
  await page.goto("/login?culture=ar-OM");
  await expect(page.locator(".ghayl-auth-shell")).toBeVisible();
  await expect(page.locator("html")).toHaveCSS("font-family", /Tajawal.*Outfit/);
  await page.goto("/login?culture=en-US");
  await expect(page.locator("html")).toHaveCSS("font-family", /^Outfit|^"Outfit"/);
  expect(await page.evaluate(() => localStorage.getItem("GhaylAI.font"))).toBe("outfit");
});
