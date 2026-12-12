import { readFileSync } from "node:fs";
import { expect, test } from "@playwright/test";
import { fakeJwt, seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";
import { mockJsonResponse } from "../helpers/api-mocks";
import { THEME } from "../helpers/tenant-theme";

const view = "Permissions.Tenants.ViewTheme";
const defaults = {
  lightPalette: THEME.lightPalette, darkPalette: THEME.darkPalette,
  typography: { fontFamily: "Arial", headingFontFamily: "Arial", fontSizeBase: 24, lineHeightBase: 2 },
  layout: { borderRadius: "20px", defaultElevation: 12 }, isDefault: false,
  brandAssets: {},
};

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
  // Native asset paths are relative to the API origin; serve the test image even when the API is offline.
  for (const icon of ["icon-192.png", "icon-512.png"]) {
    await page.route("**/" + icon, route => route.fulfill({ path: "public/" + icon, contentType: "image/png" }));
  }
});

test("view permission follows the active tenant through impersonation and exit", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/identity/permissions", [view]);
  await page.route("**/api/v1/tenants/theme", async route => {
    const acme = route.request().headers().tenant === "acme";
    await route.fulfill({ json: {
      ...defaults, lightPalette: { ...THEME.lightPalette, primary: acme ? "#336655" : "#873554" },
      brandAssets: { logoUrl: acme ? "/icon-192.png" : "/icon-512.png", faviconUrl: "/favicon-48x48.png" },
    } });
  });
  await page.goto("/?culture=ar-OM");
  const primary = () => page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue("--primary").trim());
  const logo = page.locator("aside img").first();
  await expect.poll(primary).toBe("#336655");
  await expect(logo).toHaveAttribute("src", /icon-192.png$/);
  await expect(page.locator("html")).toHaveAttribute("dir", "rtl");
  await expect(page.locator("html")).toHaveCSS("font-family", /Tajawal/);

  // A storage event mirrors the token handoff from a second tab without remounting the shell.
  const token = fakeJwt({ sub: TEST_USER.sub, tenant: "globex", act_sub: "operator", act_tenant: "root",
    exp: Math.floor(Date.now() / 1000) + 3600 });
  await page.evaluate(token => {
    localStorage.setItem("GhaylAI.dashboard.accessToken", token);
    localStorage.setItem("GhaylAI.dashboard.tenant", "globex");
    localStorage.removeItem("GhaylAI.dashboard.permissions");
    localStorage.removeItem("GhaylAI.dashboard.refreshToken");
    window.dispatchEvent(new StorageEvent("storage", { key: "GhaylAI.dashboard.accessToken" }));
  }, token);
  await expect.poll(primary).toBe("#873554");
  await expect(logo).toHaveAttribute("src", /icon-512.png$/);
  const ar = JSON.parse(readFileSync("src/locales/ar-OM/common.json", "utf8"));
  await page.route("**/api/v1/identity/impersonation/end", route => route.fulfill({ status: 204 }));
  await page.getByRole("button", { name: ar["impersonationBanner.end"] }).click();
  await expect(page).toHaveURL(/login/);
  await expect(page.locator("style[data-tenant-palette]")).toHaveCount(0);
  await expect(page.locator('link[rel=icon]')).toHaveCount(4);
  await expect(page.locator('img[src*="icon-512"]')).toHaveCount(0);
});

test("direct branding URL without permissions sends no theme request", async ({ page }) => {
  let calls = 0;
  await mockJsonResponse(page, "**/api/v1/identity/permissions", []);
  await page.route("**/api/v1/tenants/theme**", async route => {
    calls++;
    await route.fulfill({ json: defaults });
  });
  await page.goto("/settings/branding");
  await expect(page.getByRole("main")).toBeVisible();
  await expect(page.getByRole("button", { name: "Save branding" })).toHaveCount(0);
  expect(calls).toBe(0);
});

test("logo-only branding preserves personal color, defaults and configured origins", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("GhaylAI.accent", "violet"));
  await mockJsonResponse(page, "**/api/v1/identity/permissions", [view]);
  await mockJsonResponse(page, "**/api/v1/tenants/theme", {
    ...defaults, darkPalette: THEME.lightPalette,
    brandAssets: { logoUrl: "/icon-192.png", logoDarkUrl: "https://unconfigured.invalid/logo.png" },
  });
  const foreign: string[] = [];
  page.on("request", req => { if (req.url().includes("unconfigured.invalid")) foreign.push(req.url()); });
  await page.emulateMedia({ colorScheme: "dark" });
  await page.goto("/");
  await expect(page.locator("aside img").first()).toHaveAttribute("src", /icon-192.png$/);
  await expect(page.locator("style[data-tenant-palette]")).toHaveCount(0);
  await expect(page.locator("html")).toHaveClass(/accent-violet/);
  expect(foreign).toEqual([]);
});

test("save overrides a personal accent, reset restores it, and ordinary logout removes branding", async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem("GhaylAI.accent", "custom");
    localStorage.setItem("GhaylAI.accent.custom", JSON.stringify({ h: 270, c: 0.8 }));
    localStorage.setItem("GhaylAI.theme", "light");
  });
  await mockJsonResponse(page, "**/api/v1/identity/permissions", [view, "Permissions.Tenants.UpdateTheme"]);
  let saved = { ...defaults };
  await page.route("**/api/v1/tenants/theme", async route => {
    if (route.request().method() === "PUT") {
      saved = route.request().postDataJSON();
      await route.fulfill({ status: 204 });
    } else {
      await route.fulfill({ json: saved });
    }
  });
  await page.route("**/api/v1/tenants/theme/reset", async route => {
    saved = { ...defaults };
    await route.fulfill({ status: 204 });
  });
  await page.goto("/settings/branding?culture=en-US");
  const primary = () => page.evaluate(() => getComputedStyle(document.documentElement).getPropertyValue("--primary").trim());
  const editor = page.locator('input[value="#2563EB"]').first();
  await expect(editor).toBeVisible();
  const personal = await primary();
  const save = page.getByRole("button", { name: "Save branding" });
  await editor.fill("#774488");
  expect(await primary()).toBe(personal);
  await save.click();
  await expect.poll(primary).toBe("#774488");
  await page.getByRole("button", { name: "Reset branding to defaults" }).click();
  await expect.poll(primary).toBe(personal);
  expect(await page.evaluate(() => localStorage.getItem("GhaylAI.accent"))).toBe("custom");
  await editor.fill("#115599");
  await save.click();
  await expect.poll(primary).toBe("#115599");
  await page.getByRole("button", { name: "Open profile menu" }).click();
  await page.getByRole("menuitem", { name: "Sign out" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Sign out" }).click();
  await expect(page).toHaveURL(/login/);
  await expect(page.locator("style[data-tenant-palette]")).toHaveCount(0);
  await expect.poll(primary).toBe(personal);
});
