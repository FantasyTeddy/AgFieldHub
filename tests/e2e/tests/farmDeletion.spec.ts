import { createDevice, fieldUpload, uploadField } from "./agshare.ts";
import { enter, expect, test } from "./fixtures.ts";
import { farmName, farmOf, openAsMember } from "./members.ts";

/** The part of a text before the first placeholder that is not known here. */
const start = (text: string) =>
  text.replaceAll("{{farm}}", farmName).split("{{")[0];

test("an owner deletes the farm, all members see it, and cancelling brings it back (FRM-08)", async ({
  loggedIn: page,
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
  await uploadField(agOpenGps, key, crypto.randomUUID(), fieldUpload("North"));
  const sync = async () =>
    (
      await agOpenGps.get("/api/fields", {
        headers: { Authorization: `ApiKey ${key}` },
      })
    ).status();
  const farm = farmOf(page);
  const other = await openAsMember(browser, baseURL!, page, texts, {
    locale,
    viewport,
  });
  await other.page.goto(`${farm}/fields`);
  await expect(
    other.page.getByRole("link", { name: "North", exact: true }),
  ).toBeVisible();

  const deletion = texts.farm.deletion;
  const title = {
    level: 1,
    name: deletion.title.replace("{{farm}}", farmName),
  } as const;
  await page.goto(`${farm}/manage`);
  await page.getByRole("button", { name: deletion.open }).click();
  await page
    .getByRole("dialog", { name: deletion.ask.replace("{{farm}}", farmName) })
    .getByRole("button", { name: deletion.delete })
    .click();
  await expect(page.getByRole("heading", title)).toBeVisible();
  await expect(page.getByRole("dialog")).toBeHidden();
  expect(await sync()).toBe(401);

  // The member has the farm open. Whatever they do next, they see what happened to it.
  await other.page.getByRole("link", { name: "North", exact: true }).click();
  await expect(other.page.getByRole("heading", title)).toBeVisible();
  await expect(
    other.page.getByText(deletion.owners_one.split("{{names}}")[0]),
  ).toBeVisible();
  await expect(
    other.page.getByRole("button", { name: deletion.cancel }),
  ).toBeHidden();

  await page.getByRole("button", { name: deletion.cancel }).click();
  await expect(page.getByText(start(deletion.kept))).toBeVisible();
  await expect(page.getByRole("heading", title)).toBeHidden();
  expect(await sync()).toBe(200);
  await other.page.goto(`${farm}/fields`);
  await expect(
    other.page.getByRole("link", { name: "North", exact: true }),
  ).toBeVisible();
});

test("someone who deletes their account hands over the farm (FRM-05, ACC-09)", async ({
  loggedIn: page,
  user,
  texts,
  browser,
  baseURL,
  locale,
  viewport,
}) => {
  const farm = farmOf(page);
  const other = await openAsMember(browser, baseURL!, page, texts, {
    locale,
    viewport,
  });
  await page.goto("/settings");
  const form = page.getByRole("group", { name: texts.settings.delete.title });
  await enter(
    form.getByLabel(texts.settings.currentPassword, { exact: false }),
    user.password,
  );
  await form.getByRole("button", { name: texts.settings.delete.open }).click();
  const dialog = page.getByRole("dialog", { name: texts.settings.delete.ask });
  const confirm = dialog.getByRole("button", {
    name: texts.settings.delete.submit,
  });
  await confirm.click();
  await expect(
    dialog.getByText(texts.settings.delete.farms.missing),
  ).toBeVisible();
  await dialog.getByRole("combobox").selectOption({
    label: texts.settings.delete.farms.newOwner.replace(
      "{{name}}",
      other.member.name,
    ),
  });
  await confirm.click();
  await expect(
    page.getByRole("button", { name: texts.login.submit }),
  ).toBeVisible();

  // The new owner has the role at once.
  await other.page.goto(`${farm}/manage`);
  await expect(
    other.page.getByRole("button", { name: texts.farm.deletion.open }),
  ).toBeVisible();
  await expect(
    other.page.getByText(texts.farm.members.deletionScheduled),
  ).toBeVisible();
});
