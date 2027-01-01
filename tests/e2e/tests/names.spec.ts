import { enter, expect, logIn, newUnnamedUser, test } from "./fixtures.ts";

test("an account without a name is asked for it once, and then sees the page of the address (FRM-07)", async ({
  page,
  texts,
}) => {
  const user = await newUnnamedUser();
  await logIn(page, user, texts);
  const question = page.getByRole("heading", {
    level: 1,
    name: texts.name.title,
  });
  await expect(question).toBeVisible();

  // Every other address asks for it too.
  await page.goto("/devices/new");
  await expect(question).toBeVisible();
  await page.getByRole("button", { name: texts.name.submit }).click();
  await expect(page.getByText(texts.errors.InvalidName)).toBeVisible();
  await enter(
    page.getByRole("textbox", { name: texts.name.label }),
    "Anna Müller",
  );
  await page.getByRole("button", { name: texts.name.submit }).click();
  await expect(question).toBeHidden();
  await expect(page).toHaveURL(/\/farms\/[^/]+\/devices\/new$/);

  await page
    .getByRole("button", { name: `${texts.account.menu}: Anna Müller` })
    .click();
  await page.getByRole("menuitem", { name: texts.account.logout }).click();
  await logIn(page, user, texts);
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();
});
