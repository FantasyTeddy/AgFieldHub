import { enter, expect, logIn, test } from "./fixtures.ts";

test("a user deletes their account, is told when, and cancels the deletion at login (ACC-09)", async ({
  page,
  user,
  texts,
}) => {
  await logIn(page, user, texts);
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();

  await page.goto("/settings");
  const form = page.getByRole("group", { name: texts.settings.delete.title });
  await enter(
    form.getByLabel(texts.settings.currentPassword, { exact: false }),
    user.password,
  );
  await form
    .getByRole("button", { name: texts.settings.delete.submit })
    .click();

  // Logged out, with the date in view.
  await expect(
    page.getByRole("button", { name: texts.login.submit }),
  ).toBeVisible();
  await expect(
    page.getByText(texts.settings.delete.done.split("{{date}}")[0]),
  ).toBeVisible();

  // Logging in again says the account is being deleted, and offers to keep it.
  await enter(
    page.getByRole("textbox", { name: texts.login.email, exact: true }),
    user.email,
  );
  await enter(
    page.getByRole("textbox", { name: texts.login.password, exact: true }),
    user.password,
  );
  await page.getByRole("button", { name: texts.login.submit }).click();
  await expect(
    page
      .getByRole("alert")
      .getByText(texts.login.deletionScheduled.split("{{date}}")[0]),
  ).toBeVisible();
  await page.getByRole("button", { name: texts.login.cancelDeletion }).click();

  // Logged in again, on the page the user was on.
  await expect(
    page.getByRole("heading", { level: 1, name: texts.settings.title }),
  ).toBeVisible();
  await expect(
    page.getByRole("group", { name: texts.settings.delete.title }),
  ).toBeVisible();
});
