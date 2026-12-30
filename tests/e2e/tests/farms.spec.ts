import type { Page } from "@playwright/test";
import {
  agOpenGpsDevice,
  createDevice,
  fieldUpload,
  uploadField,
} from "./agshare.ts";
import { expect, test, type Texts } from "./fixtures.ts";

async function switchTo(page: Page, texts: Texts, from: string, to: string) {
  await page
    .getByRole("button", {
      name: texts.farm.open.replace("{{name}}", from),
      exact: true,
    })
    .click();
  await page.getByRole("menuitem", { name: to }).click();
}

const farmIdOf = (page: Page) =>
  /\/farms\/([^/]+)/.exec(new URL(page.url()).pathname)![1];

test("a second farm has its own fields, and the bell covers both (FRM-01, FRM-06)", async ({
  loggedIn: page,
  user,
  texts,
  playwright,
  baseURL,
  clientAddress,
}) => {
  const agOpenGps = await playwright.request.newContext({
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": clientAddress },
  });
  const oldKey = await createDevice(page, "Fendt 724");
  await uploadField(
    agOpenGps,
    oldKey,
    crypto.randomUUID(),
    fieldUpload("North"),
  );

  // With one farm, creating another is in the menu of the account.
  const accountMenu = page.getByRole("button", {
    name: `${texts.account.menu}: ${user.name}`,
  });
  await accountMenu.click();
  await page.getByRole("menuitem", { name: texts.farm.new.title }).click();
  await page
    .getByRole("textbox", { name: texts.farm.name })
    .fill("Baker & Sons");
  await page.getByRole("button", { name: texts.farm.new.create }).click();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();
  const newFarm = farmIdOf(page);

  // A device of the new farm only sees that farm. Two of them get into conflict.
  const first = agOpenGpsDevice(
    agOpenGps,
    await createDevice(page, "John Deere", newFarm),
  );
  const second = agOpenGpsDevice(
    agOpenGps,
    await createDevice(page, "Claas", newFarm),
  );
  const id = crypto.randomUUID();
  await first.fullUpload(id, fieldUpload("South", { side: 100 }));
  await second.download(id);
  await first.fullUpload(id, fieldUpload("South", { side: 120 }));
  await second.patchBoundary(id, fieldUpload("South", { side: 150 }));

  await page.goto(`/farms/${newFarm}/fields`);
  await expect(
    page.getByRole("link", { name: "South", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("link", { name: "North", exact: true }),
  ).toBeHidden();

  // The other farm opens at the same place.
  await switchTo(page, texts, "Baker & Sons", texts.farm.mine);
  await expect(page).toHaveURL(/\/farms\/[^/]+\/fields$/);
  expect(farmIdOf(page)).not.toBe(newFarm);
  await expect(
    page.getByRole("link", { name: "North", exact: true }),
  ).toBeVisible();
  await expect(
    page.getByRole("link", { name: "South", exact: true }),
  ).toBeHidden();

  // The bell leads from here into the other farm.
  await page.reload();
  await page
    .getByRole("button", {
      name: texts.bell.count_one.replace("{{count}}", "1"),
    })
    .click();
  await page
    .getByRole("dialog", { name: texts.bell.label })
    .getByRole("link", { name: /^South.*Baker & Sons/ })
    .click();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.fields.conflicts.pageTitle.replace("{{name}}", "South"),
    }),
  ).toBeVisible();
  expect(farmIdOf(page)).toBe(newFarm);

  // The back button returns to the farm before.
  await page.goBack();
  await expect(
    page.getByRole("link", { name: "North", exact: true }),
  ).toBeVisible();
});

test("an owner renames the farm (FRM-01)", async ({
  loggedIn: page,
  user,
  texts,
}) => {
  await page
    .getByRole("button", { name: `${texts.account.menu}: ${user.name}` })
    .click();
  await page.getByRole("menuitem", { name: texts.farm.manage }).click();
  const farm = page.getByRole("dialog", { name: texts.farm.mine });
  await farm.getByRole("textbox", { name: texts.farm.name }).fill("Müller");
  await farm.getByRole("button", { name: texts.settings.name.save }).click();
  await expect(page.getByRole("dialog", { name: "Müller" })).toBeVisible();
  await page.reload();
  await expect(page.getByRole("dialog", { name: "Müller" })).toBeVisible();
});

test("a farm of others does not exist for a user (FRM-06)", async ({
  loggedIn: page,
  texts,
}) => {
  await page.goto(`/farms/${crypto.randomUUID()}/fields`);
  await expect(
    page.getByRole("heading", { level: 1, name: texts.notFound.title }),
  ).toBeVisible();
});
