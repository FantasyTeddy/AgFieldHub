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
    /**
     * A new user for this test only. Tests change what they find, for example the language, so no two tests share a
     * user.
     */
    user: User;
    /**
     * The client address of this test, sent as X-Forwarded-For. Failed logins and invalid keys are slowed down per
     * address (NFR-10), so tests must not share one.
     */
    clientAddress: string;
    /** A page in which the test's user is logged in, in the project's language. */
    loggedIn: Page;
  },
  object
>({
  // Every page is checked for violations of the server's Content-Security-Policy: a violation means that something the
  // web interface needs is blocked, or that something unexpected tried to run.
  page: async ({ page }, use) => {
    const violations: string[] = [];
    page.on("console", (message) => {
      if (/Content.Security.Policy/i.test(message.text())) {
        violations.push(message.text());
      }
    });
    await use(page);
    expect(violations).toEqual([]);
  },
  // Playwright reads the fixtures a fixture needs from this pattern, so it must be present even when empty.
  // oxlint-disable-next-line no-empty-pattern
  user: async ({}, use) => use(await addUser()),
  // oxlint-disable-next-line no-empty-pattern
  clientAddress: async ({}, use) => {
    const [a, b, c] = crypto.getRandomValues(new Uint8Array(3));
    await use(`10.${a}.${b}.${c}`);
  },
  extraHTTPHeaders: async ({ clientAddress }, use) =>
    use({ "X-Forwarded-For": clientAddress }),
  language: async ({ locale }, use) =>
    use(locale?.startsWith("de") ? "de" : "en"),
  texts: async ({ language }, use) => use(allTexts[language]),
  phone: async ({ viewport }, use) => use((viewport?.width ?? 1280) < 768),
  loggedIn: async ({ page, user, texts }, use) => {
    await logIn(page, user, texts);
    // A new user has chosen no language, so the interface follows the browser's language, the project's (LANG-01).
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

export { expect };
