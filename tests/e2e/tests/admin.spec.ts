import type { Browser, Page } from "@playwright/test";
import {
  enter,
  enterName,
  expect,
  logIn,
  test,
  type Texts,
  type User,
} from "./fixtures.ts";

/** A browser of the user, in the project's language, from an address of its own (failed logins count per address). */
async function userBrowser(browser: Browser, locale: string | undefined) {
  const [a, b, c] = crypto.getRandomValues(new Uint8Array(3));
  return browser.newContext({
    locale,
    extraHTTPHeaders: { "X-Forwarded-For": `10.${a}.${b}.${c}` },
  });
}

/** Logs the admin in and waits for the dashboard, so that the login is complete before the test goes on. */
async function logInAsAdmin(page: Page, texts: Texts) {
  await enterName(test.info().project.use.baseURL!, admin);
  await logIn(page, admin, texts);
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();
}

/**
 * The row of an account or invitation: the list comes in pages, so the address is searched first (other tests add accounts
 * all the time).
 */
async function findRow(page: Page, texts: Texts, email: string) {
  await enter(
    page.getByRole("searchbox", { name: texts.admin.users.search }),
    email,
  );
  const list = page.getByRole("list", { name: texts.admin.users.title });
  await expect(list.getByRole("listitem")).toHaveCount(1);
  return list.getByRole("listitem");
}

/** The admin from the configuration of the end-to-end server (playwright.config.ts). */
const admin: User = {
  email: "admin@example.com",
  password: "the admin password of the end-to-end tests",
  name: "Admin",
};

test.describe("admin area (ACC-07)", () => {
  test("a reset link made by the admin lets the user set a new password (ACC-05)", async ({
    page,
    browser,
    user,
    texts,
    locale,
  }) => {
    await logInAsAdmin(page, texts);
    await page
      .getByRole("button", { name: new RegExp(texts.account.menu) })
      .click();
    await page.getByRole("menuitem", { name: texts.account.admin }).click();
    await expect(
      page.getByRole("heading", { level: 1, name: texts.admin.title }),
    ).toBeVisible();

    await (
      await findRow(page, texts, user.email)
    )
      .getByRole("link", { name: new RegExp(user.email) })
      .click();
    await page
      .getByRole("button", { name: texts.admin.users.resetLink, exact: true })
      .click();
    const card = page.getByRole("region", {
      name: texts.admin.link.resetTitle.replace("{{email}}", user.email),
    });
    const link = await card
      .getByRole("textbox", { name: texts.admin.link.label })
      .inputValue();
    await expect(
      card.getByRole("img", { name: texts.admin.link.qr }),
    ).toBeVisible();

    // The user opens the link in a browser of their own.
    const context = await userBrowser(browser, locale);
    const userPage = await context.newPage();
    await userPage.goto(link);
    await enter(
      userPage.getByRole("textbox", { name: texts.reset.password }),
      "a new and uncommon password for the test",
    );
    await userPage.getByRole("button", { name: texts.reset.submit }).click();
    await expect(
      userPage.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await context.close();
  });

  test("a disabled user is told so at login, and can log in again once enabled", async ({
    page,
    browser,
    user,
    texts,
    locale,
  }) => {
    await logInAsAdmin(page, texts);
    await page.goto("/admin");
    await (
      await findRow(page, texts, user.email)
    )
      .getByRole("link", { name: new RegExp(user.email) })
      .click();
    await expect(
      page.getByRole("heading", { level: 2, name: user.name }),
    ).toBeVisible();
    await page
      .getByRole("button", { name: texts.admin.users.disable, exact: true })
      .click();
    const dialog = page.getByRole("dialog", {
      name: texts.admin.users.disableTitle.replace("{{email}}", user.email),
    });
    await dialog
      .getByRole("button", { name: texts.admin.users.disable, exact: true })
      .click();
    await expect(dialog).toBeHidden();
    await expect(page.getByText(texts.admin.users.disabledNote)).toBeVisible();

    const context = await userBrowser(browser, locale);
    const userPage = await context.newPage();
    await logIn(userPage, user, texts);
    await expect(userPage.getByRole("alert")).toHaveText(
      texts.errors.AccountDisabled,
    );

    await page
      .getByRole("button", { name: texts.admin.users.enable, exact: true })
      .click();
    await expect(page.getByText(texts.admin.users.disabledNote)).toHaveCount(0);
    await logIn(userPage, user, texts);
    await expect(
      userPage.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await context.close();
  });

  test("an invited person creates an account with the invited address (ACC-02, ACC-05)", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    const email = `invited-${crypto.randomUUID()}@example.com`;
    await logInAsAdmin(page, texts);
    await page.goto("/admin");
    await page
      .getByRole("button", { name: texts.admin.invitations.invite })
      .click();
    await enter(
      page.getByRole("textbox", { name: texts.admin.invitations.email }),
      email,
    );
    await page
      .getByRole("button", { name: texts.admin.invitations.create })
      .click();
    const card = page.getByRole("region", {
      name: texts.admin.invitations.invitedTitle.replace("{{email}}", email),
    });
    const link = await card
      .getByRole("textbox", { name: texts.admin.link.label })
      .inputValue();
    expect(link).toContain("/invitation#token=");
    await expect(await findRow(page, texts, email)).toContainText(
      texts.admin.users.invited,
    );

    const context = await userBrowser(browser, locale);
    const invited = await context.newPage();
    await invited.goto(link);
    await expect(invited.getByText(email, { exact: true })).toBeVisible();
    await enter(
      invited.getByRole("textbox", { name: texts.name.label }),
      "Lea Frei",
    );
    await enter(
      invited.getByRole("textbox", {
        name: texts.invitation.password,
        exact: true,
      }),
      "the password of the invited farmer",
    );
    await invited
      .getByRole("button", { name: texts.invitation.submit })
      .click();
    await expect(
      invited.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await context.close();

    // Before, the invitation is listed at the top; afterwards the account, and the invitation is used up.
    await page.reload();
    const row = await findRow(page, texts, email);
    await expect(row).not.toContainText(texts.admin.users.invited);
    await expect(
      row.getByRole("link", { name: new RegExp(email) }),
    ).toBeVisible();
  });

  test("the admin backs up now and sees the backup and the version (OPS-03)", async ({
    page,
    texts,
  }) => {
    await logInAsAdmin(page, texts);
    await page.goto("/admin");
    await page.getByRole("tab", { name: texts.admin.tabs.backups }).click();
    await page.getByRole("button", { name: texts.admin.backups.now }).click();

    // Other tests may back up at the same time; the state settles on the newest backup.
    const done = texts.admin.backups.ok.split("{{time}}")[0];
    await expect(page.getByText(done, { exact: false })).toBeVisible({
      timeout: 30_000,
    });
    await expect(page.getByText(texts.admin.backups.running)).toHaveCount(0);

    await page.getByRole("tab", { name: texts.admin.tabs.server }).click();
    await expect(page.getByText(/^AgFieldHub \d+\.\d+\.\d+/)).toBeVisible();
  });
});
