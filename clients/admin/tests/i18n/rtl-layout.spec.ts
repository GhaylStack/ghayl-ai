import { expect, test } from "@playwright/test";
import { showPortugueseLanguage } from "../helpers/legacy-language";
import { fakeJwt, seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installAdminShellMocks, ADMIN_PERMS, paged } from "../helpers/shell-mocks";
import { mockJsonResponse } from "../helpers/api-mocks";
import { readFileSync } from "node:fs";
import path from "node:path";

const labels = (locale: string): Record<string, string> =>
  JSON.parse(readFileSync(path.resolve("src/locales", locale, "common.json"), "utf8").replace(/^\uFEFF/, ""));

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, { ...TEST_USER, permissions: [...ADMIN_PERMS] });
  await installAdminShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/tenants**", paged([], { totalCount: 0 }));
  await mockJsonResponse(page, "**/api/v1/billing/plans**", []);
  await mockJsonResponse(page, "**/api/v1/billing/invoices**", paged([], { totalCount: 0 }));
});

for (const [locale, dir] of [["ar-OM", "rtl"], ["en-US", "ltr"], ["pt-BR", "ltr"]] as const) {
  test(`${locale}: document, desktop navigation and portal menu use the same direction`, async ({ page }) => {
    const l = labels(locale);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/?culture=${locale}`);
    await expect(page.locator("html")).toHaveAttribute("lang", locale);
    await expect(page.locator("html")).toHaveAttribute("dir", dir);
    // The aside's label is an exact, localized accessible name.
    const nav = page.locator(`aside[aria-label="${l["shell.primaryNav"]}"]`);
    await expect(nav).toBeVisible();
    const box = await nav.boundingBox();
    expect(box).not.toBeNull();
    if (dir === "rtl") expect(box!.x + box!.width).toBeGreaterThan(1400);
    else expect(box!.x).toBeLessThan(10);
    await page.getByRole("button", { name: l["shell.openProfileMenu"] }).click();
    const dropdown = page.locator('[data-slot="dropdown-menu-content"]');
    await expect(dropdown).toBeVisible();
    await expect(dropdown).toHaveCSS("direction", dir);
    // Default Oman deployment: Arabic first, English second; Portuguese hidden, not removed.
    const languageItems = dropdown.getByRole("menuitem", { name: /^(العربية \(عُمان\)|English \(US\)|Português \(BR\))$/ });
    await expect(languageItems).toHaveText([l["language.arOM"], l["language.enUS"]]);
    await expect(dropdown.getByRole("menuitem", { name: l["language.ptBR"], exact: true })).toHaveCount(0);
    const language = dropdown.getByRole("menuitem", { name: l["language.arOM"], exact: true });
    await expect(language).toBeVisible();
    const icon = await language.locator("svg").first().boundingBox();
    const label = await language.getByText(l["language.arOM"], { exact: true }).boundingBox();
    expect(icon).not.toBeNull();
    expect(label).not.toBeNull();
    if (dir === "rtl") expect(icon!.x).toBeGreaterThan(label!.x);
    else expect(icon!.x).toBeLessThan(label!.x);
  });

  test(`${locale}: mobile drawer opens at inline start`, async ({ page }) => {
    const l = labels(locale);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(`/?culture=${locale}`);
    await expect(page.locator("html")).toHaveAttribute("dir", dir);
    await page.getByRole("button", { name: l["shell.openNavMenu"] }).click();
    const drawer = page.getByRole("dialog", { name: l["shell.primaryNav"] });
    await expect(drawer).toBeVisible();
    await expect.poll(async () => {
      const rect = await drawer.boundingBox();
      if (!rect) return Number.POSITIVE_INFINITY;
      return dir === "rtl" ? Math.abs(390 - rect.x - rect.width) : Math.abs(rect.x);
    }).toBeLessThan(3);
    await page.keyboard.press("Escape");
    await expect(drawer).toBeHidden();
  });
}

// Switching language in an already-mounted app must update Radix's portal context too.
test("live switch: English -> Arabic -> Portuguese -> English", async ({ page }) => {
  await showPortugueseLanguage(page);
  let locale = "en-US";
  await page.route("**/api/v1/identity/profile", async (route) => {
    if (route.request().method() === "PUT") {
      locale = route.request().postDataJSON().locale;
      await route.fulfill({ status: 200 });
      return;
    }
    if (route.request().method() !== "GET") {
      await route.fallback();
      return;
    }
    await route.fulfill({
      status: 200,
      headers: { "Content-Type": "application/json", "ETag": '"rtl-profile"', "Access-Control-Expose-Headers": "ETag" },
      body: JSON.stringify({ id: TEST_USER.sub, email: TEST_USER.email,
        firstName: TEST_USER.firstName, lastName: TEST_USER.lastName, phoneNumber: "",
        isActive: true, emailConfirmed: true, locale }),
    });
  });
  await page.route("**/api/v1/identity/token/refresh", async (route) => {
    const token = fakeJwt({ sub: TEST_USER.sub, email: TEST_USER.email, tenant: TEST_USER.tenant,
      given_name: TEST_USER.firstName, family_name: TEST_USER.lastName,
      name: `${TEST_USER.firstName} ${TEST_USER.lastName}`, locale, permissions: [...ADMIN_PERMS],
      exp: Math.floor(Date.now() / 1000) + 3600, iat: Math.floor(Date.now() / 1000) });
    await route.fulfill({ status: 200, json: { token, refreshToken: "rtl-test-refresh" } });
  });
  await page.goto("/?culture=en-US");
  await page.getByRole("button", { name: labels("en-US")["shell.openProfileMenu"] }).click();
  const dropdown = page.locator('[data-slot="dropdown-menu-content"]');
  for (const [tag, key, dir] of [["ar-OM", "language.arOM", "rtl"], ["pt-BR", "language.ptBR", "ltr"], ["en-US", "language.enUS", "ltr"]] as const) {
    const label = labels(locale)[key];
    await dropdown.getByRole("menuitem", { name: label, exact: true }).click();
    await expect(page.locator("html")).toHaveAttribute("lang", tag);
    await expect(page.locator("html")).toHaveAttribute("dir", dir);
    await expect(dropdown).toHaveCSS("direction", dir);
    await expect.poll(() => locale).toBe(tag);
  }
});
