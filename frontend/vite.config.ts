import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

// Address of the AgFieldHub host during development (see src/AgFieldHub.Host/Properties/launchSettings.json).
const backend = "http://localhost:5080";

export default defineConfig({
  plugins: [react()],
  server: {
    // Forward the AgShare-compatible API and the web API to the backend (ADR-0021).
    proxy: {
      "/api": backend,
      "/app/api": backend,
    },
  },
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
  },
});
