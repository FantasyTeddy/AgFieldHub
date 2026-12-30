import type { Browser, Page } from "@playwright/test";
import { createDevice, fieldUpload, uploadField } from "./agshare.ts";
import {
  enterName,
  expect,
  logIn,
  newUnnamedUser,
  test,
  type Texts,
  type User,
} from "./fixtures.ts";
import { addMember } from "./members.ts";

/** Someone else with a browser of their own, who is a member of the user's farm and has another one. */
async function openAsMember(
  browser: Browser,
  baseURL: string,
  owner: User,
  texts: Texts,
  options: Parameters<Browser["newContext"]>[0],
) {
  const member = await newUnnamedUser();
  await enterName(baseURL, member);
  addMember(owner, member);
  const [a, b, c] = crypto.getRandomValues(new Uint8Array(3));
  const context = await browser.newContext({
    ...options,
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": `10.${a}.${b}.${c}` },
  });
  const page = await context.newPage();
  await logIn(page, member, texts);
  // The farm the account got when it was created is without fields.
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();
  return { member, page };
}

const farmOf = (page: Page) =>
  /^\/farms\/[^/]+/.exec(new URL(page.url()).pathname)![0];

test("an owner changes a role and removes the member, who notices it (FRM-02, FRM-04)", async ({
  loggedIn: page,
  user,
  texts,
  browser,
  baseURL,
  playwright,
  clientAddress,
  locale,
  viewport,
}) => {
  const agOpenGps = await playwright.request.newContext({
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": clientAddress },
  });
  const key = await createDevice(page, "Fendt 724");
  const north = crypto.randomUUID();
  await uploadField(agOpenGps, key, north, fieldUpload("North"));
  const farm = farmOf(page);
  const other = await openAsMember(browser, baseURL!, user, texts, {
    locale,
    viewport,
  });
  const { name } = other.member;

  // The member sees the field, moves it to the trash, and cannot delete it for good.
  await other.page.goto(`${farm}/fields`);
  await other.page.getByRole("link", { name: "North", exact: true }).click();
  await other.page
    .getByRole("button", { name: texts.trash.moveToTrash })
    .click();
  await other.page
    .getByRole("dialog")
    .getByRole("button", { name: texts.trash.moveToTrash })
    .click();
  await expect(other.page.getByText(texts.trash.inTrashText)).toBeVisible();
  await other.page.goto(`${farm}/fields/trash`);
  await expect(
    other.page.getByRole("button", { name: texts.trash.restore }),
  ).toBeVisible();
  await expect(
    other.page.getByRole("button", { name: texts.trash.remove }),
  ).toBeHidden();

  // The owner sees who did it.
  await page.goto(`${farm}/fields/trash`);
  await expect(page.getByText(name)).toBeVisible();

  // As an owner, the other person can delete fields for good.
  await page.goto(`${farm}/manage`);
  const roles = page.getByRole("combobox", {
    name: texts.farm.members.roleOf.replace("{{name}}", name),
  });
  await expect(page.getByText(texts.farm.members.onlyOwner)).toBeVisible();
  await roles.selectOption("Owner");
  await page
    .getByRole("button", { name: texts.farm.members.makeOwner.action })
    .click();
  await expect(roles).toHaveValue("Owner");
  await expect(page.getByText(texts.farm.members.onlyOwner)).toBeHidden();
  await other.page.reload();
  await expect(
    other.page.getByRole("button", { name: texts.trash.remove }),
  ).toBeVisible();

  // Removing leads the other person to their own farm.
  await page
    .getByRole("listitem")
    .filter({ hasText: name })
    .getByRole("button", { name: texts.farm.members.remove.button })
    .click();
  await page
    .getByRole("button", { name: texts.farm.members.remove.action })
    .click();
  await expect(
    page.getByRole("listitem").filter({ hasText: name }),
  ).toBeHidden();
  await other.page
    .getByRole("navigation")
    .getByRole("link", { name: texts.nav.devices })
    .click();
  await expect(
    other.page.getByText(
      texts.farm.members.gone.replace("{{farm}}", texts.farm.mine),
    ),
  ).toBeVisible();
  await expect(other.page).toHaveURL(
    ({ pathname }) =>
      pathname.startsWith("/farms/") && !pathname.startsWith(farm),
  );
  // The address changes shortly before the page of the farm is there.
  await expect(
    other.page.getByRole("heading", { name: texts.dashboard.welcome.title }),
  ).toBeVisible();
  await other.page.goto(`${farm}/fields`);
  await expect(
    other.page.getByRole("heading", { level: 1, name: texts.notFound.title }),
  ).toBeVisible();
  await other.page.context().close();
});

test("a member leaves the farm in its window (FRM-04, FRM-06)", async ({
  loggedIn: page,
  user,
  texts,
  browser,
  baseURL,
  locale,
  viewport,
}) => {
  const farm = farmOf(page);
  const other = await openAsMember(browser, baseURL!, user, texts, {
    locale,
    viewport,
  });
  await other.page.goto(farm);
  await other.page.goto(`${farm}/manage`);
  const leave = other.page.getByRole("button", {
    name: texts.farm.members.leave.action,
  });
  await leave.click();
  await other.page
    .getByRole("dialog", {
      name: texts.farm.members.leave.title.replace("{{farm}}", texts.farm.mine),
    })
    .getByRole("button", { name: texts.farm.members.leave.action })
    .click();
  await expect(other.page).toHaveURL(
    ({ pathname }) =>
      pathname.startsWith("/farms/") && !pathname.startsWith(farm),
  );
  await expect(other.page.getByRole("dialog")).toBeHidden();

  await page.goto(`${farm}/manage`);
  await expect(page.getByText(user.email)).toBeVisible();
  await expect(page.getByText(other.member.email)).toBeHidden();
  await other.page.context().close();
});
