import { execFile } from "node:child_process";
import { promisify } from "node:util";
import { test as base, expect, type Page } from "@playwright/test";
import de from "../../../frontend/src/i18n/locales/de.json" with { type: "json" };
import en from "../../../frontend/src/i18n/locales/en.json" with { type: "json" };

const run = promisify(execFile);

export type Texts = typeof en;

/** The texts of the web interface in each language. */
export const allTexts: Record<"en" | "de", Texts> = { en, de };

export interface User {
  email: string;
  password: string;
}

/** Creates a user with the management command, as an operator does until registration exists (M4). */
async function addUser(): Promise<User> {
  const email = `farmer-${crypto.randomUUID()}@example.com`;
  const { stdout } = await run(
    "dotnet",
    ["../../artifacts/host/AgFieldHub.Host.dll", "user", "add", email],
    {
      env: {
        ...process.env,
        AgFieldHub__DataFolder: process.env.AGFIELDHUB_E2E_DATA_FOLDER,
      },
    },
  );
  const password = /Password: (\S+)/.exec(stdout)?.[1];
  if (password === undefined) {
    throw new Error(`The user could not be created: ${stdout}`);
  }
  return { email, password };
}

export const test = base.extend<
  {
    /** The language of the project, from the browser locale. */
    language: "en" | "de";
    /** The texts of the web interface in the project's language. */
    texts: Texts;
    /** Whether the project has a phone screen (UI-07). */
    phone: boolean;
    /** A page in which the worker's user is logged in, in the project's language. */
    loggedIn: Page;
  },
  { user: User }
>({
  // Playwright reads the fixtures a fixture needs from this pattern, so it must be present even when empty.
  // oxlint-disable-next-line no-empty-pattern
  user: [async ({}, use) => use(await addUser()), { scope: "worker" }],
  language: async ({ locale }, use) =>
    use(locale?.startsWith("de") ? "de" : "en"),
  texts: async ({ language }, use) => use(allTexts[language]),
  phone: async ({ viewport }, use) => use((viewport?.width ?? 1280) < 768),
  loggedIn: async ({ page, user, language, texts }, use) => {
    await logIn(page, user, texts);
    // Wait for the login to finish: it replaces the antiforgery token.
    await expect(
      page.getByRole("navigation", { name: texts.nav.label }),
    ).toBeVisible();
    // Another test of the worker's user may have chosen a language (LANG-01).
    const response = await page.request.put("/app/api/account/preferences", {
      data: { language, unitSystem: "Metric", colorScheme: "Auto" },
      headers: { "X-XSRF-TOKEN": await xsrfToken(page) },
    });
    expect(response.ok()).toBe(true);
    await page.reload();
    await expect(
      page.getByRole("heading", { level: 1, name: texts.dashboard.title }),
    ).toBeVisible();
    await use(page);
  },
});

export async function logIn(page: Page, user: User, texts: Texts) {
  await page.goto("/");
  await page
    .getByRole("textbox", { name: texts.login.email, exact: true })
    .fill(user.email);
  await page
    .getByRole("textbox", { name: texts.login.password, exact: true })
    .fill(user.password);
  await page.getByRole("button", { name: texts.login.submit }).click();
}

async function xsrfToken(page: Page): Promise<string> {
  const cookies = await page.context().cookies();
  const token = cookies.find((cookie) => cookie.name === "XSRF-TOKEN")?.value;
  if (token === undefined) {
    throw new Error("The antiforgery cookie is missing.");
  }
  return decodeURIComponent(token);
}

export { expect };
