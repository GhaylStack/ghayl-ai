import type { Page } from "@playwright/test";

/** Exercise the still-supported Portuguese switcher in a deployment that opts in. */
export async function showPortugueseLanguage(page: Page): Promise<void> {
  await page.route("**/config.json", async (route) => {
    const response = await route.fetch();
    if (!response.ok()) throw new Error(`Runtime config failed: ${response.status()}`);
    const config = await response.json();
    await route.fulfill({ response, json: { ...config, showPortugueseLanguage: true } });
  });
}
