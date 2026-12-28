import type { APIRequestContext } from "@playwright/test";
import { expect, test } from "./fixtures.ts";

/** The connection test of AgOpenGPS: the field list with the API key. */
async function connectionTest(request: APIRequestContext, apiKey: string) {
  const response = await request.get("/api/fields", {
    headers: { Authorization: `ApiKey ${apiKey}` },
  });
  return response.status();
}

test("a device is set up, confirmed live, given a new key and revoked (DEV-01, DEV-02, DEV-03, DEV-05)", async ({
  loggedIn: page,
  texts,
  playwright,
  baseURL,
  clientAddress,
}) => {
  // AgOpenGPS has no cookies of the browser.
  const agOpenGps = await playwright.request.newContext({
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": clientAddress },
  });
  const name = `Tractor ${crypto.randomUUID().slice(0, 8)}`;

  await page.goto("/devices");
  await page.getByRole("link", { name: texts.devices.add }).click();
  await expect(page.getByText(texts.devices.new.recommendation)).toBeVisible();
  await page.getByRole("textbox", { name: texts.devices.new.name }).fill(name);
  await page.getByRole("button", { name: texts.devices.new.create }).click();

  const keyInput = page.getByRole("textbox", {
    name: texts.devices.key.label,
    exact: true,
  });
  const apiKey = await keyInput.inputValue();
  expect(apiKey).toMatch(/^AgFieldHub-/);
  await expect(
    page.getByRole("textbox", { name: texts.devices.new.serverAddress }),
  ).toHaveValue(new URL(baseURL!).origin);
  await expect(page.getByText(texts.devices.new.waiting)).toBeVisible();

  // The connection test in AgOpenGPS makes the confirmation appear without reloading (DEV-02).
  expect(await connectionTest(agOpenGps, apiKey)).toBe(200);
  await expect(
    page.getByText(texts.devices.new.connected.replace("{{name}}", name)),
  ).toBeVisible({ timeout: 10_000 });

  // The list shows when the device was last seen (DEV-03), and the key is not shown again (DEV-05).
  await page.getByRole("link", { name: texts.devices.new.done }).click();
  await expect(page).toHaveURL(/\/devices$/);
  const item = page.getByRole("listitem").filter({ hasText: name });
  await expect(item).toBeVisible();
  await expect(item).not.toContainText(texts.devices.neverSeen);
  await expect(page.getByText(apiKey)).toHaveCount(0);

  // A new key replaces the old one (DEV-05). It is shown on its own until the device has used it.
  await item.getByRole("link", { name }).click();
  await page
    .getByRole("button", { name: texts.devices.detail.replaceKey })
    .click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.devices.detail.replaceKey })
    .click();
  const newKey = await page
    .getByRole("textbox", { name: texts.devices.key.label, exact: true })
    .inputValue();
  expect(newKey).not.toBe(apiKey);
  await expect(
    page.getByRole("button", { name: texts.devices.detail.revoke }),
  ).toHaveCount(0);
  expect(await connectionTest(agOpenGps, apiKey)).toBe(401);
  expect(await connectionTest(agOpenGps, newKey)).toBe(200);
  await expect(
    page.getByText(texts.devices.new.connected.replace("{{name}}", name)),
  ).toBeVisible({ timeout: 10_000 });
  await page.getByRole("button", { name: texts.devices.new.done }).click();

  // A revoked key is rejected (DEV-01).
  await page.getByRole("button", { name: texts.devices.detail.revoke }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.devices.detail.revoke })
    .click();
  await expect(
    page.getByRole("button", { name: texts.devices.detail.revoke }),
  ).toHaveCount(0);
  await page.goto("/devices");
  await expect(item).toContainText(texts.devices.revoked);
  expect(await connectionTest(agOpenGps, newKey)).toBe(401);

  await agOpenGps.dispose();
});
