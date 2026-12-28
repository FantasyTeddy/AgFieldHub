import { appendFileSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join } from "node:path";
import react from "@vitejs/plugin-react";
import license from "rollup-plugin-license";
import satisfies from "spdx-satisfies";
import type { Plugin } from "vite";
import { defineConfig } from "vitest/config";
// Licence policy for shipped dependencies (ADR-0023, ADR-0026), shared with the NuGet check.
import allowedLicences from "../.config/allowed-licences.json" with { type: "json" };
import licenceExceptions from "../.config/licence-exceptions.json" with { type: "json" };

// Address of the AgFieldHub host during development (see src/AgFieldHub.Host/Properties/launchSettings.json).
const backend = "http://localhost:5080";

const exceptions = licenceExceptions.npm.map(
  (exception: { package: string }) => exception.package,
);

const notices = "dist/THIRD-PARTY-NOTICES.txt";

// Fonts reach the bundle through style sheets, which the licence plugin does not see. OFL-1.1 is allowed for fonts only
// (ADR-0023), so it is not in the shared list.
const fonts = ["@fontsource-variable/atkinson-hyperlegible-next"];

interface FontManifest {
  version: string;
  license: string;
}

/** Checks the licences of the fonts and adds them to the notices. */
function fontNotices(): Plugin {
  const { resolve } = createRequire(import.meta.url);
  return {
    name: "font-notices",
    apply: "build",
    enforce: "post",
    closeBundle() {
      for (const font of fonts) {
        const manifest = resolve(`${font}/package.json`);
        const { version, license: licence }: FontManifest = JSON.parse(
          readFileSync(manifest, "utf8"),
        );
        if (licence !== "OFL-1.1") {
          throw new Error(`The font ${font} has the licence ${licence}.`);
        }
        const text = readFileSync(join(dirname(manifest), "LICENSE"), "utf8");
        appendFileSync(
          notices,
          `\n---\n\nName: ${font}\nVersion: ${version}\nLicense: ${licence}\nLicense Copyright:\n===\n\n${text}`,
        );
      }
    },
  };
}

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
        output: { file: notices },
      },
    }),
    fontNotices(),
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
