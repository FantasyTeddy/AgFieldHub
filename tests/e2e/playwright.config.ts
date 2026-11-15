import { defineConfig, devices, type Project } from "@playwright/test";

const port = 5180;
const baseURL = `http://127.0.0.1:${port}`;

const browsers = [
  { name: "chromium", device: devices["Desktop Chrome"], supportsMobile: true },
  {
    name: "firefox",
    device: devices["Desktop Firefox"],
    supportsMobile: false,
  },
  { name: "webkit", device: devices["Desktop Safari"], supportsMobile: true },
];

// Phone width from requirement UI-07.
const phoneViewport = { width: 360, height: 780 };

// Languages of the web interface (ADR-0010). Until language selection exists, only the browser locale differs.
const languages = [
  { name: "en", locale: "en-GB" },
  { name: "de", locale: "de-DE" },
];

// One project per browser, screen size and language, for example "chromium-phone-de".
// CI runs "chromium-*" on every change and all projects in the extended workflow (ADR-0021).
const projects: Project[] = browsers.flatMap((browser) =>
  ["desktop", "phone"].flatMap((screen) =>
    languages.map((language) => ({
      name: `${browser.name}-${screen}-${language.name}`,
      use: {
        ...browser.device,
        locale: language.locale,
        ...(screen === "phone"
          ? {
              viewport: phoneViewport,
              isMobile: browser.supportsMobile,
              hasTouch: browser.supportsMobile,
            }
          : {}),
      },
    })),
  ),
);

export default defineConfig({
  testDir: "./tests",
  fullyParallel: true,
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
    env: { ASPNETCORE_URLS: baseURL },
    reuseExistingServer: !process.env.CI,
  },
});
