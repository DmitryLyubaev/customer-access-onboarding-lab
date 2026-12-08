import { defineConfig, devices } from "@playwright/test";

export default defineConfig({
  testDir: "./e2e",
  testMatch: "**/*.spec.mjs",
  workers: 1,
  timeout: 40_000,
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"] } }],
});
