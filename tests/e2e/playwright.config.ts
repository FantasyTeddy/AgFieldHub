import { mkdtempSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { defineConfig, devices, type Project } from "@playwright/test";

const port = 5180;
const baseURL = `http://127.0.0.1:${port}`;

// Each test run starts the host with an empty data folder (ADR-0021). Workers inherit the variable.
process.env.AGFIELDHUB_E2E_DATA_FOLDER ??= mkdtempSync(
  join(tmpdir(), "agfieldhub-e2e-"),
);

// Firefox has no mobile emulation, so its phone projects only use the narrow viewport.
const browsers = [
  {
    name: "chromium",
    desktop: devices["Desktop Chrome"],
    phone: devices["Pixel 7"],
  },
  {
    name: "firefox",
    desktop: devices["Desktop Firefox"],
    phone: devices["Desktop Firefox"],
  },
  {
    name: "webkit",
    desktop: devices["Desktop Safari"],
    phone: devices["iPhone 15"],
  },
];

// Phone width from requirement UI-07.
const phoneViewport = { width: 360, height: 780 };

// Each screen size has one of the languages of the web interface (ADR-0010), so that both are tested in every browser without
// running every combination (ADR-0040). The browser locale sets the language, also after the login (tests/fixtures.ts).
const screens = [
  { name: "desktop", language: "en", locale: "en-GB" },
  { name: "phone", language: "de", locale: "de-DE" },
] as const;

// One project per browser and screen size, for example "chromium-phone-de".
// CI runs each browser in its own job (ADR-0025).
const projects: Project[] = browsers.flatMap((browser) =>
  screens.map((screen) => ({
    name: `${browser.name}-${screen.name}-${screen.language}`,
    use: {
      ...(screen.name === "phone"
        ? { ...browser.phone, viewport: phoneViewport }
        : browser.desktop),
      locale: screen.locale,
    },
  })),
);

export default defineConfig({
  testDir: "./tests",
  fullyParallel: true,
  // Half of the processors in CI: with more, WebKit gets much slower there. Locally, the tests wait for the browser
  // much of the time, so more of them run at once, and a little is left for other work.
  workers: process.env.CI ? "50%" : "90%",
  // Several tests start a server of their own, which takes long on the computers of GitHub. Checks have their own, shorter limit.
  timeout: process.env.CI ? 60_000 : 30_000,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL,
    trace: "on-first-retry",
    // Dialogs appear at once: a click while one still slides into place misses its button.
    contextOptions: { reducedMotion: "reduce" },
  },
  projects,
  // Runs the published host (npm run host:publish).
  webServer: {
    command: "dotnet ../../artifacts/host/AgFieldHub.Host.dll",
    url: baseURL,
    env: {
      ASPNETCORE_URLS: baseURL,
      AgFieldHub__DataFolder: process.env.AGFIELDHUB_E2E_DATA_FOLDER,
      // The update check asks this server instead of GitHub, which finds no release (OPS-06).
      AgFieldHub__ReleaseSource: `${baseURL}/api/no-release`,
      // The browsers count as a reverse proxy, so that each test can send its own client address (tests/fixtures.ts).
      AgFieldHub__TrustedProxies__0: "127.0.0.1",
      AgFieldHub__TrustedProxies__1: "::1",
      // The admin account comes from the configuration, so that the server is set up (ACC-01). The first start itself is
      // tested on servers of its own (tests/setup.spec.ts).
      AgFieldHub__Admin__Email: "admin@example.com",
      AgFieldHub__Admin__Password: "the admin password of the end-to-end tests",
    },
    reuseExistingServer: !process.env.CI,
  },
});
