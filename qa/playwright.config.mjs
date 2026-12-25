import { defineConfig } from "playwright/test";

// QA_URL points the tests at an app that is already running (npm run serve). Never at the live one: the tests place orders.
export default defineConfig({
  testDir: "tests",
  outputDir: "results",
  globalSetup: "./setup.mjs",
  fullyParallel: true,
  workers: process.env.CI ? 3 : 4,
  retries: 0,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: process.env.CI ? [["github"], ["list"], ["html", { outputFolder: "report", open: "never" }]] : [["list"]],
  use: { baseURL: "http://localhost:3000", timezoneId: "Asia/Kathmandu", locale: "en-GB", trace: "retain-on-failure", screenshot: "only-on-failure", serviceWorkers: "block" },
  webServer: { command: "node serve.mjs", url: "http://localhost:3009", timeout: 120_000, reuseExistingServer: true, gracefulShutdown: { signal: "SIGTERM", timeout: 5_000 } },
});
