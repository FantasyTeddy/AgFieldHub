import { enter, expect, logIn, test } from "./fixtures.ts";

test.describe("account settings", () => {
  test("a new password logs out the other browsers and is the new login (UI-09, ADR-0018)", async ({
    loggedIn: page,
    browser,
    user,
    texts,
    locale,
    extraHTTPHeaders,
  }) => {
    // A second browser with its own session, as on another computer.
    const otherContext = await browser.newContext({ locale, extraHTTPHeaders });
    const other = await otherContext.newPage();
    await logIn(other, user, texts);
    await expect(
      other.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();

    const newPassword = `${user.password} and more`;
    await page.goto("/settings");
    const form = page.getByRole("group", {
      name: texts.settings.password.title,
    });
    await enter(
      form.getByRole("textbox", {
        name: texts.settings.currentPassword,
        exact: true,
      }),
      user.password,
    );
    await enter(
      form.getByRole("textbox", {
        name: texts.settings.password.new,
        exact: true,
      }),
      newPassword,
    );
    await form
      .getByRole("button", { name: texts.settings.password.save })
      .click();
    await expect(form.getByText(texts.settings.password.saved)).toBeVisible();

    // This browser stays logged in; the other one is sent to the login.
    await page.reload();
    await expect(
      page.getByRole("heading", { level: 1, name: texts.settings.title }),
    ).toBeVisible();
    await other.reload();
    await expect(
      other.getByRole("heading", { name: texts.login.title }),
    ).toBeVisible();

    await logIn(other, { ...user, password: newPassword }, texts);
    await expect(
      other.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await otherContext.close();
  });

  test("a new email address is the new login (UI-09)", async ({
    loggedIn: page,
    user,
    texts,
  }) => {
    const email = `farmer-${crypto.randomUUID()}@example.com`;
    await page.goto("/settings");
    const form = page.getByRole("group", { name: texts.settings.email.title });
    await enter(
      form.getByRole("textbox", {
        name: texts.settings.email.new,
        exact: true,
      }),
      email,
    );
    await enter(
      form.getByRole("textbox", {
        name: texts.settings.currentPassword,
        exact: true,
      }),
      user.password,
    );
    await form.getByRole("button", { name: texts.settings.email.save }).click();
    await expect(form.getByText(texts.settings.email.saved)).toBeVisible();
    await expect(form.getByText(email)).toBeVisible();

    await page.context().clearCookies();
    await logIn(page, { ...user, email }, texts);
    await expect(
      page.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
  });

  test("a wrong current password changes nothing (UI-09)", async ({
    loggedIn: page,
    user,
    texts,
  }) => {
    await page.goto("/settings");
    const form = page.getByRole("group", {
      name: texts.settings.password.title,
    });
    await enter(
      form.getByRole("textbox", {
        name: texts.settings.currentPassword,
        exact: true,
      }),
      "not the password at all",
    );
    await enter(
      form.getByRole("textbox", {
        name: texts.settings.password.new,
        exact: true,
      }),
      "a new and long password",
    );
    await form
      .getByRole("button", { name: texts.settings.password.save })
      .click();
    await expect(form.getByRole("alert")).toHaveText(
      texts.errors.WrongPassword,
    );

    // The old password still logs in.
    await page.context().clearCookies();
    await logIn(page, user, texts);
    await expect(
      page.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
  });
});
