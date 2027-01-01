import type { Page } from "@playwright/test";
import {
  agOpenGpsDevice,
  createDevice,
  fieldUpload,
  uploadField,
} from "./agshare.ts";
import { enter, expect, test, type Texts } from "./fixtures.ts";

/** Opens the menu of the open farm, and chooses an item: another farm, for example. */
async function choose(page: Page, texts: Texts, farm: string, item: string) {
  await page
    .getByRole("button", {
      name: texts.farm.open.replace("{{name}}", farm),
      exact: true,
    })
    .click();
  await page.getByRole("menuitem", { name: item }).click();
}

const farmIdOf = (page: Page) =>
  /\/farms\/([^/]+)/.exec(new URL(page.url()).pathname)![1];

test("a second farm has its own fields, and the bell covers both (FRM-01, FRM-06)", async ({
  loggedIn: page,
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

  await choose(page, texts, texts.farm.mine, texts.farm.new.title);
  await enter(
    page.getByRole("textbox", { name: texts.farm.name }),
    "Baker & Sons",
  );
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
  await choose(page, texts, "Baker & Sons", texts.farm.mine);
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
  texts,
}) => {
  await choose(page, texts, texts.farm.mine, texts.farm.manage);
  const farm = page.getByRole("dialog", { name: texts.farm.mine });
  await enter(farm.getByRole("textbox", { name: texts.farm.name }), "Müller");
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
