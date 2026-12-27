import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

// The API must be running: docker compose up -d
const api = "http://localhost:8080";

export default defineConfig({
  // /accounts, /alerts and others are addresses of the API.
  base: "/app/",
  plugins: [react()],
  // Small files stay as files: the security policy does not allow data: addresses.
  build: { assetsInlineLimit: 0 },
  server: {
    proxy: Object.fromEntries(
      ["/users", "/sessions", "/accounts", "/categories", "/reports", "/alerts"].map((path) => [path, api]),
    ),
  },
  test: {
    environment: "jsdom",
    include: ["src/**/*.test.{ts,tsx}"],
    restoreMocks: true,
  },
});
