import { createDevice, fieldUpload, uploadField } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("fields are listed, shown on a map, and their history compared (UI-04, UI-05, VER-07)", async ({
  loggedIn: page,
  texts,
  playwright,
  baseURL,
  clientAddress,
}) => {
  // The test acts as AgOpenGPS: it uploads fields with a device key.
  const agOpenGps = await playwright.request.newContext({
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": clientAddress },
  });
  const apiKey = await createDevice(page, "Fendt 724");
  const northId = crypto.randomUUID();
  await uploadField(
    agOpenGps,
    apiKey,
    northId,
    fieldUpload("North", { lines: [["AB 1", 10]] }),
  );
  await uploadField(
    agOpenGps,
    apiKey,
    crypto.randomUUID(),
    fieldUpload("North copy", { east: 50 }),
  );
  await uploadField(
    agOpenGps,
    apiKey,
    crypto.randomUUID(),
    fieldUpload("South", { east: 5_000 }),
  );
  // A second upload of North adds a line: a new version.
  await uploadField(
    agOpenGps,
    apiKey,
    northId,
    fieldUpload("North", {
      lines: [
        ["AB 1", 10],
        ["AB 2", 30],
      ],
    }),
  );

  // The list: each field with its area; overlapping fields are marked as possible duplicates (VER-07). Wider screens
  // show a table, phones a list.
  await page.goto("/fields");
  const entries = page.getByRole("row").or(page.getByRole("listitem"));
  const north = entries.filter({
    has: page.getByRole("link", { name: "North", exact: true }),
  });
  await expect(north).toContainText(
    texts.fields.duplicate.replace("{{names}}", "North copy"),
  );
  const south = entries.filter({
    has: page.getByRole("link", { name: "South", exact: true }),
  });
  await expect(south).toBeVisible();
  await expect(south).not.toContainText(
    texts.fields.duplicate.replace("{{names}}", ""),
  );

  // The map shows the outlines (UI-04).
  await page.getByText(texts.fields.view.map, { exact: true }).click();
  const map = page.getByRole("region", { name: texts.fields.mapLabel });
  await expect(map).toBeVisible();
  await expect(map.locator("path.leaflet-interactive")).toHaveCount(3);

  // The field page: the history with what each version changed (UI-05).
  await page.getByText(texts.fields.view.list, { exact: true }).click();
  await north.getByRole("link", { name: "North", exact: true }).click();
  await expect(
    page.getByRole("heading", { level: 1, name: "North" }),
  ).toBeVisible();
  const lineAdded = texts.fields.change
    .replace(
      "{{part}}",
      texts.fields.parts.GuidanceLine.replace("{{name}}", "AB 2"),
    )
    .replace("{{change}}", texts.fields.changes.Added);
  await expect(page.getByText(lineAdded)).toBeVisible();

  // Comparing the first version with the current one.
  await page.getByRole("button", { name: texts.fields.detail.compare }).click();
  await expect(
    page.getByRole("heading", {
      name: texts.fields.detail.comparing.replace("{{number}}", "1"),
    }),
  ).toBeVisible();
  await expect(
    page.getByRole("listitem").filter({ hasText: lineAdded }).first(),
  ).toBeVisible();

  await agOpenGps.dispose();
});

test("other users' fields cannot be opened", async ({
  loggedIn: page,
  texts,
}) => {
  await page.goto(`/fields/${crypto.randomUUID()}`);

  await expect(
    page.getByRole("heading", { level: 1, name: texts.fields.notFound }),
  ).toBeVisible();
});

test("field and line names are shown as text, never as HTML", async ({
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
  const apiKey = await createDevice(page, "Fendt 724");
  const name = '<img src=x onerror="window.injected=1">';
  await uploadField(
    agOpenGps,
    apiKey,
    crypto.randomUUID(),
    fieldUpload(name, { lines: [[name, 10]] }),
  );

  // Hovering over the field and the line on the maps shows their names as tooltips.
  await page.goto("/fields");
  await page.getByText(texts.fields.view.map, { exact: true }).click();
  const fieldOutline = page.locator("path.leaflet-interactive").first();
  await fieldOutline.hover();
  await expect(page.locator(".leaflet-tooltip")).toHaveText(name);

  await page.goto("/fields");
  await page.getByRole("link", { name }).click();
  await page.locator("path.leaflet-interactive").nth(1).hover({ force: true });
  await expect(page.locator(".leaflet-tooltip").first()).toHaveText(name);

  expect(await page.evaluate(() => "injected" in window)).toBe(false);
  expect(await page.locator(".leaflet-tooltip img").count()).toBe(0);
  await agOpenGps.dispose();
});

test("an earlier version is restored, and a device downloads it (VER-06)", async ({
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
  const apiKey = await createDevice(page, "Fendt 724");
  const id = crypto.randomUUID();
  await uploadField(agOpenGps, apiKey, id, fieldUpload("North", { side: 100 }));
  await uploadField(agOpenGps, apiKey, id, fieldUpload("North", { side: 120 }));
  const download = async () => {
    const response = await agOpenGps.get(`/api/fields/${id}`, {
      headers: { Authorization: `ApiKey ${apiKey}` },
    });
    const field: unknown = await response.json();
    // The download format has the boundary as a list of rings of points.
    const rings =
      typeof field === "object" && field !== null && "Boundaries" in field
        ? field.Boundaries
        : undefined;
    if (!Array.isArray(rings) || !Array.isArray(rings[0])) {
      throw new Error("The download has no boundary.");
    }
    return Math.max(
      ...(rings[0] as unknown[]).map((point) =>
        typeof point === "object" && point !== null && "Longitude" in point
          ? Number(point.Longitude)
          : Number.NaN,
      ),
    );
  };
  const before = await download();

  await page.goto("/fields");
  await page.getByRole("link", { name: "North", exact: true }).click();
  await page.getByRole("button", { name: texts.fields.detail.compare }).click();
  await page.getByRole("button", { name: texts.fields.detail.restore }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText(texts.fields.detail.restoreAction);
  await dialog
    .getByRole("button", { name: texts.fields.detail.restore })
    .click();

  await expect(
    page.getByText(
      texts.fields.detail.restored
        .replace("{{number}}", "1")
        .replace("{{newNumber}}", "3"),
    ),
  ).toBeVisible();
  // The history shows the restore as a version made in the web interface.
  // The entry of the new version starts with the restore, followed by what it changed.
  const restoredEntry = texts.fields.detail.restoredVersion.replace(
    "{{number}}",
    "1",
  );
  await expect(page.getByText(new RegExp(`^${restoredEntry}, `))).toBeVisible();
  await expect(page.getByText(texts.fields.detail.webInterface)).toBeVisible();

  // The device's next download has the restored, smaller boundary.
  expect(await download()).toBeLessThan(before);
  await agOpenGps.dispose();
});
