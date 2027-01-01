import type { APIRequestContext } from "@playwright/test";
import { createDevice, fieldUpload, uploadField } from "./agshare.ts";
import { enter, expect, test } from "./fixtures.ts";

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
  await enter(
    page.getByRole("textbox", { name: texts.devices.new.name }),
    name,
  );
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

  // It never sent anything, so it can be deleted (DEV-01).
  await item.getByRole("link").click();
  await page.getByRole("button", { name: texts.devices.delete.action }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.devices.delete.action })
    .click();
  await expect(page).toHaveURL(/\/devices$/);
  await expect(item).toHaveCount(0);

  await agOpenGps.dispose();
});

test("on a wide window, the map beside a device points out what it changed last (DEV-06)", async ({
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
  const fendt = await createDevice(page, "Fendt 724");
  const deere = await createDevice(page, "John Deere");
  const upload = (key: string, name: string, east: number) =>
    uploadField(
      agOpenGps,
      key,
      crypto.randomUUID(),
      fieldUpload(name, { east }),
    );
  await upload(fendt, "West", 0);
  await upload(deere, "East", 1_000);

  await page.setViewportSize({ width: 1700, height: 900 });
  await page.goto("/");
  const map = page.getByRole("region", { name: texts.fields.mapLabel });
  const outlines = map.locator("path.leaflet-interactive");
  await expect(outlines).toHaveCount(2);

  // The map gives room to the page, and still shows all fields.
  await page
    .getByRole("navigation", { name: texts.nav.label })
    .getByRole("link", { name: texts.nav.devices })
    .click();
  const heading = page.getByRole("heading", {
    name: texts.devices.connect.title,
  });
  await expect(heading).toBeVisible();
  const allInView = async () => {
    const area = (await map.boundingBox())!;
    for (const outline of await outlines.all()) {
      const box = (await outline.boundingBox())!;
      expect(box.x).toBeGreaterThan(area.x);
      expect(box.x + box.width).toBeLessThan(area.x + area.width);
    }
  };
  await expect(allInView).toPass();
  const title = (await heading.boundingBox())!;
  expect(title.x + title.width).toBeLessThanOrEqual(
    (await map.boundingBox())!.x,
  );

  // Only the field of the opened device keeps its name on the map; the other one is pale.
  await page.getByRole("link", { name: /^Fendt 724/ }).click();
  await expect(map.getByText("East", { exact: true })).toHaveCount(0);
  await expect(map.getByText("West", { exact: true })).toBeVisible();
  await expect(page.getByText(texts.fields.legend.pale)).toBeVisible();

  // A narrower window has only the page.
  await page.setViewportSize({ width: 1500, height: 900 });
  await expect(map).toBeHidden();
  await expect(
    page.getByRole("region", { name: texts.devices.changes.title }),
  ).toBeVisible();

  // Wide again, but less than before.
  await page.setViewportSize({ width: 1620, height: 700 });
  await expect(map).toBeVisible();
  await expect(allInView).toPass();
});
