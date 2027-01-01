import type { Browser, BrowserContextOptions, Page } from "@playwright/test";
import {
  enter,
  enterName,
  expect,
  newUnnamedUser,
  test,
  type Texts,
} from "./fixtures.ts";

const farmName = "Miller Farm";

/** Another person with a browser of their own, from an address of its own (failed logins count per address). */
async function visitor(browser: Browser, options: BrowserContextOptions) {
  const [a, b, c] = crypto.getRandomValues(new Uint8Array(3));
  const context = await browser.newContext({
    ...options,
    extraHTTPHeaders: { "X-Forwarded-For": `10.${a}.${b}.${c}` },
  });
  return context.newPage();
}

/** Invites someone in the window of the farm, and gives the link. The first invitation names the farm. */
async function invite(
  page: Page,
  texts: Texts,
  email: string,
  { role = "Member", first = true } = {},
) {
  const { invitations } = texts.farm;
  await page
    .getByRole("button", { name: invitations.invite, exact: true })
    .click();
  const form = page.getByRole("form", { name: invitations.invite });
  if (first) {
    await enter(form.getByRole("textbox", { name: texts.farm.name }), farmName);
  }
  await enter(form.getByRole("textbox", { name: invitations.email }), email);
  await form
    .getByRole("combobox", { name: invitations.role })
    .selectOption(role);
  await form
    .getByRole("button", { name: invitations.create, exact: true })
    .click();
  const card = page.getByRole("region", {
    name: texts.admin.invitations.invitedTitle.replace("{{email}}", email),
  });
  return card
    .getByRole("textbox", { name: texts.admin.link.label })
    .inputValue();
}

const farmOf = (page: Page) =>
  /^\/farms\/[^/]+/.exec(new URL(page.url()).pathname)![0];

const joinedToast = (texts: Texts) =>
  texts.join.done.replace("{{farm}}", farmName);

test("an owner invites someone, who creates an account and is in the farm (FRM-03, ACC-02)", async ({
  loggedIn: page,
  texts,
  browser,
  locale,
  viewport,
}) => {
  const farm = farmOf(page);
  const email = `jan-${crypto.randomUUID()}@example.com`;
  await page.goto(`${farm}/manage`);
  const link = await invite(page, texts, email);
  await expect(page.getByRole("dialog", { name: farmName })).toBeVisible();
  const row = page.getByRole("listitem").filter({ hasText: email });
  await expect(row).toContainText(texts.admin.users.invited);

  const jan = await visitor(browser, { locale, viewport });
  await jan.goto(link);
  await expect(
    jan.getByRole("heading", {
      level: 1,
      name: texts.join.title.replace("{{farm}}", farmName),
    }),
  ).toBeVisible();
  await expect(jan.getByText(email, { exact: true })).toBeVisible();
  await enter(
    jan.getByRole("textbox", { name: texts.name.label }),
    "Jan Novak",
  );
  await enter(
    jan.getByRole("textbox", { name: texts.invitation.password, exact: true }),
    "the password of the invited farmer",
  );
  await jan.getByRole("button", { name: texts.join.create }).click();
  await expect(jan.getByText(joinedToast(texts))).toBeVisible();
  await expect(jan).toHaveURL(({ pathname }) => pathname === farm);

  // The owner sees the person in place of the invitation, which works once.
  await page.reload();
  await expect(row).toContainText("Jan Novak");
  await expect(row).not.toContainText(texts.admin.users.invited);
  const late = await visitor(browser, { locale, viewport });
  await late.goto(link);
  await expect(late.getByRole("alert")).toHaveText(texts.errors.InvalidLink);
  await jan.context().close();
  await late.context().close();
});

test("someone with an account logs in on the page of the invitation and joins as an owner (FRM-03)", async ({
  loggedIn: page,
  texts,
  browser,
  baseURL,
  locale,
  viewport,
}) => {
  const farm = farmOf(page);
  const email = `eva-${crypto.randomUUID()}@example.com`;
  await page.goto(`${farm}/manage`);
  const link = await invite(page, texts, email, { role: "Owner" });

  const eva = await newUnnamedUser();
  await enterName(baseURL!, eva);
  const other = await visitor(browser, { locale, viewport });
  await other.goto(link);
  await other.getByRole("link", { name: texts.join.haveAccount }).click();
  await enter(
    other.getByRole("textbox", { name: texts.login.email, exact: true }),
    eva.email,
  );
  await enter(
    other.getByRole("textbox", { name: texts.login.password, exact: true }),
    eva.password,
  );
  await other.getByRole("button", { name: texts.login.submit }).click();

  await expect(other.getByText(eva.email)).toBeVisible();
  await expect(
    other.getByText(texts.join.sentTo.replace("{{email}}", email)),
  ).toBeVisible();
  await expect(
    other.getByText(texts.join.farmStays.replace("{{farm}}", texts.farm.mine)),
  ).toBeVisible();
  await other.getByRole("button", { name: texts.join.submit }).click();
  await expect(other.getByText(joinedToast(texts))).toBeVisible();
  await expect(other).toHaveURL(({ pathname }) => pathname === farm);

  // As an owner, she can invite others.
  await other.goto(`${farm}/manage`);
  await expect(
    other.getByRole("button", { name: texts.farm.invitations.invite }),
  ).toBeVisible();
  await other.context().close();
});

test("a new link replaces the old one, and a cancelled invitation no longer works (FRM-03)", async ({
  loggedIn: page,
  texts,
  browser,
  locale,
  viewport,
}) => {
  const email = `kim-${crypto.randomUUID()}@example.com`;
  await page.goto(`${farmOf(page)}/manage`);
  const first = await invite(page, texts, email);
  const row = page.getByRole("listitem").filter({ hasText: email });
  await row
    .getByRole("button", { name: texts.admin.invitations.newLink })
    .click();
  const shown = page.getByRole("textbox", { name: texts.admin.link.label });
  await expect(shown).not.toHaveValue(first);
  const second = await shown.inputValue();

  const kim = await visitor(browser, { locale, viewport });
  await kim.goto(first);
  await expect(kim.getByRole("alert")).toHaveText(texts.errors.InvalidLink);
  // Only what follows "#" changes, which does not load the page again.
  await kim.goto(second);
  await expect(
    kim.getByRole("button", { name: texts.join.create }),
  ).toBeVisible();

  await row
    .getByRole("button", { name: texts.admin.invitations.cancel })
    .click();
  await expect(page.getByText(email)).toHaveCount(0);
  await kim.reload();
  await expect(kim.getByRole("alert")).toHaveText(texts.errors.InvalidLink);
  await kim.context().close();
});
