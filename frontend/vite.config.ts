import react from "@vitejs/plugin-react";
import license from "rollup-plugin-license";
import satisfies from "spdx-satisfies";
import { defineConfig } from "vitest/config";
// Licence policy for shipped dependencies (ADR-0023, ADR-0026), shared with the NuGet check.
import allowedLicences from "../.config/allowed-licences.json" with { type: "json" };
import licenceExceptions from "../.config/licence-exceptions.json" with { type: "json" };

// Address of the AgFieldHub host during development (see src/AgFieldHub.Host/Properties/launchSettings.json).
const backend = "http://localhost:5080";

const exceptions = licenceExceptions.npm.map(
  (exception: { package: string }) => exception.package,
);

export default defineConfig({
  plugins: [
    react(),
    // Checks the licence of every package in the bundle and writes the notices that ship with it.
    license({
      thirdParty: {
        allow: {
          test: (dependency) =>
            (dependency.name !== null &&
              exceptions.includes(dependency.name)) ||
            (dependency.license !== null &&
              satisfies(dependency.license, allowedLicences)),
          failOnUnlicensed: true,
          failOnViolation: true,
        },
        output: { file: "dist/THIRD-PARTY-NOTICES.txt" },
      },
    }),
  ],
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
    // More than one wait of a test may take (src/test/setup.ts).
    testTimeout: 15_000,
  },
});
