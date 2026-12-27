import { defineConfig, devices } from "@playwright/test";
import { address } from "./e2e/server";

export default defineConfig({
  testDir: "e2e",
  globalSetup: "./e2e/server.ts",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  workers: 4,
  reporter: "list",
  use: { ...devices["Desktop Chrome"], baseURL: address, actionTimeout: 10_000, trace: "retain-on-failure" },
});
