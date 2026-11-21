import type { Browser, Page } from "@playwright/test";
import { expect, logIn, test, type Texts, type User } from "./fixtures.ts";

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
  await logIn(page, admin, texts);
  await expect(
    page.getByRole("heading", { level: 1, name: texts.dashboard.title }),
  ).toBeVisible();
}

/** The admin from the configuration of the end-to-end server (playwright.config.ts). */
const admin: User = {
  email: "admin@example.com",
  password: "the admin password of the end-to-end tests",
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

    await page
      .getByRole("list", { name: texts.admin.users.title })
      .getByRole("button", { name: new RegExp(user.email) })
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
    await userPage
      .getByRole("textbox", { name: texts.reset.password })
      .fill("a new and uncommon password for the test");
    await userPage.getByRole("button", { name: texts.reset.submit }).click();
    await expect(
      userPage.getByRole("heading", {
        level: 1,
        name: texts.dashboard.title,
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
    const row = page
      .getByRole("list", { name: texts.admin.users.title })
      .getByRole("button", { name: new RegExp(user.email) });
    await row.click();
    await page
      .getByRole("button", { name: texts.admin.users.disable, exact: true })
      .click();
    const dialog = page.getByRole("dialog");
    await dialog
      .getByRole("button", { name: texts.admin.users.disable, exact: true })
      .click();
    await expect(dialog).toBeHidden();
    await expect(row).toContainText(texts.admin.users.disabled);

    const context = await userBrowser(browser, locale);
    const userPage = await context.newPage();
    await logIn(userPage, user, texts);
    await expect(userPage.getByRole("alert")).toHaveText(
      texts.errors.AccountDisabled,
    );

    await page
      .getByRole("button", { name: texts.admin.users.enable, exact: true })
      .click();
    await expect(row).not.toContainText(texts.admin.users.disabled);
    await logIn(userPage, user, texts);
    await expect(
      userPage.getByRole("heading", {
        level: 1,
        name: texts.dashboard.title,
      }),
    ).toBeVisible();
    await context.close();
  });
});
