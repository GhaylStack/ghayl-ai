import { defineConfig, devices } from "@playwright/test";

// These tests use the running API, database, and language model. No routes or
// API responses are mocked. Start those services in the same network context.
export default defineConfig({
  testDir: "./tests/live",
  timeout: 600_000,
  expect: { timeout: 20_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [
    ["list"],
    ["json", { outputFile: "test-results-live/report.json" }],
  ],
  outputDir: "test-results-live/artifacts",
  use: {
    baseURL: process.env.GHAYL_AI_E2E_BASE_URL ?? "http://localhost:5174",
    ...devices["Desktop Chrome"],
    viewport: { width: 1440, height: 1000 },
    launchOptions: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH
      ? { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH }
      : undefined,
    actionTimeout: 20_000,
    navigationTimeout: 30_000,
    // Live traces can contain credentials and bearer tokens. Keep them off.
    trace: "off",
    screenshot: "only-on-failure",
  },
  webServer:
    process.env.GHAYL_AI_E2E_START_VITE === "true"
      ? {
          command: "npm run dev -- --host 127.0.0.1",
          url: process.env.GHAYL_AI_E2E_BASE_URL ?? "http://localhost:5174",
          reuseExistingServer: true,
          timeout: 60_000,
        }
      : undefined,
});
