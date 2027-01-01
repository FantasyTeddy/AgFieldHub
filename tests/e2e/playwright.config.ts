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

// Languages of the web interface (ADR-0010). The browser locale sets the language of the login page; the tests set the
// account's language to the same one (tests/fixtures.ts).
const languages = [
  { name: "en", locale: "en-GB" },
  { name: "de", locale: "de-DE" },
];

// One project per browser, screen size and language, for example "chromium-phone-de".
// CI runs each browser in its own job (ADR-0025).
const projects: Project[] = browsers.flatMap((browser) =>
  ["desktop", "phone"].flatMap((screen) =>
    languages.map((language) => ({
      name: `${browser.name}-${screen}-${language.name}`,
      use: {
        ...(screen === "phone"
          ? { ...browser.phone, viewport: phoneViewport }
          : browser.desktop),
        locale: language.locale,
      },
    })),
  ),
);

export default defineConfig({
  testDir: "./tests",
  fullyParallel: true,
  // By default, Playwright uses half of the processors. The tests wait for the browser much of the time, so more of them run
  // at once; locally, a little is left for other work.
  workers: process.env.CI ? "100%" : "90%",
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL,
    trace: "on-first-retry",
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
