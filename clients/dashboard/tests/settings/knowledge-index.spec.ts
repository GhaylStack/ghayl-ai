import { expect, test } from "@playwright/test";
import { mockJsonResponse } from "../helpers/api-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";

const url = "/settings/knowledge-index";
const api = "**/api/v1/knowledge/index/";
const profile = { slot: "primary", artifactSha256: "a".repeat(64), dimensions: 384 };
const generation = {
  ...profile, id: "11111111-1111-4111-8111-111111111111",
  previouslyActive: false, indexedChunks: 0, profileConfigured: true,
};

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", ["Permissions.Knowledge.ManageIndex"]);
});

test("a direct visit without permission makes no index request", async ({ page }) => {
  await mockJsonResponse(page, "**/api/v1/identity/permissions", []);
  let reads = 0;
  await page.route(api, route => { reads++; return route.abort(); });
  await page.goto(url);
  await expect(page.getByText(/Index management requires/)).toBeVisible();
  await expect(page.locator('a[href="/settings/knowledge-index"]')).toHaveCount(0);
  expect(reads).toBe(0);
});

test("one batch, first activation conflict, fresh rollback and confirmed inactive removal", async ({ page }) => {
  const retained = { ...generation, id: "22222222-2222-4222-8222-222222222222", previouslyActive: true, indexedChunks: 1 };
  const current = { ...retained, id: "33333333-3333-4333-8333-333333333333" };
  const state = {
    activeGenerationId: null as string | null, currentChunks: 1, configuredProfiles: [profile],
    generations: [] as (typeof generation)[],
  };
  const writes: unknown[] = [];
  await page.route(api + "**", async route => {
    const request = route.request();
    if (request.method() === "GET") return route.fulfill({ json: state });
    const path = new URL(request.url()).pathname.split("/generations")[1];
    writes.push([request.method(), path, request.postDataJSON()]);
    if (!path) state.generations = [{ ...generation }];
    if (path.endsWith("/advance")) state.generations[0].indexedChunks = 1;
    if (path.endsWith("/activate")) {
      state.activeGenerationId = current.id;
      state.generations.push(current, retained);
      return route.fulfill({ status: 409, json: { detail: "internal detail" } });
    }
    if (path.endsWith("/rollback")) state.activeGenerationId = retained.id;
    if (request.method() === "DELETE") state.generations = state.generations.filter(g => g.id !== generation.id);
    return route.fulfill({ status: 204, body: "" });
  });
  await page.goto(url);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await expect(button("Stage candidate profile")).toHaveCount(0);
  await button("Stage primary profile").click();
  await expect(button("Activate")).toBeDisabled();
  await button("Process one batch").click();
  await button("Activate").click();
  await expect(page.getByText(/operation conflicted/)).toBeVisible();
  await expect(page.getByText("internal detail")).toHaveCount(0);
  await button("Switch back").click();
  const row = page.locator("section").filter({ has: page.getByRole("heading", { name: "Staged " + generation.id }) }).last();
  await row.getByRole("button", { name: "Remove generation" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Cancel" }).click();
  expect(writes).toHaveLength(4);
  await row.getByRole("button", { name: "Remove generation" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Remove generation" }).click();
  await expect(row).toHaveCount(0);
  expect(writes).toEqual([
    ["POST", "", { profile: "primary", expectedArtifactSha256: profile.artifactSha256, expectedDimensions: profile.dimensions }],
    ["POST", "/" + generation.id + "/advance", null],
    ["POST", "/" + generation.id + "/activate", { expectedActiveGenerationId: null }],
    ["POST", "/" + retained.id + "/rollback", { expectedActiveGenerationId: current.id }],
    ["DELETE", "/" + generation.id, null],
  ]);
});

test("an unauthorized write is never automatically replayed", async ({ page }) => {
  await mockJsonResponse(page, api, {
    activeGenerationId: null, currentChunks: 0, configuredProfiles: [profile], generations: [],
  });
  let writes = 0;
  let refreshes = 0;
  await page.route("**/token/refresh", route => { refreshes++; return route.abort(); });
  await page.route(api + "generations", route => {
    writes++;
    return route.fulfill({ status: 401, json: {} });
  });
  await page.goto(url);
  await page.getByRole("button", { name: "Stage primary profile" }).click();
  await expect(page.getByText(/Could not confirm completion/)).toBeVisible();
  expect(writes).toBe(1);
  expect(refreshes).toBe(0);
});
