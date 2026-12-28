import { agOpenGpsDevice, createDevice, fieldUpload } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("a notice's replaced variant is restored and an attention entry applied, and devices download them (CON-06)", async ({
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
  const first = agOpenGpsDevice(
    agOpenGps,
    await createDevice(page, "Fendt 724"),
  );
  const second = agOpenGpsDevice(
    agOpenGps,
    await createDevice(page, "Second tractor"),
  );
  // The first device creates the field and the second downloads it. The first widens the boundary; the second, whose read
  // before its upload shows that change, uploads a boundary of its own: a notice.
  const id = crypto.randomUUID();
  await first.fullUpload(id, fieldUpload("North", { side: 100 }));
  await second.download(id);
  await first.fullUpload(id, fieldUpload("North", { side: 120 }));
  await second.fullUpload(id, fieldUpload("North", { side: 150 }));
  const widest = await first.eastEdge(id);

  await page.goto("/fields");
  await page.getByRole("link", { name: "North", exact: true }).click();
  const section = page.getByRole("region", {
    name: texts.fields.entries.title,
  });
  const noticeTitle = texts.fields.entries.noticeTitle.replace(
    "{{device}}",
    "Second tractor",
  );
  await expect(section).toContainText(noticeTitle);

  // The replaced variant on the map, dashed beside the field.
  const outlines = page
    .getByRole("region", {
      name: texts.fields.detail.mapLabel.replace("{{name}}", "North"),
    })
    .locator("path.leaflet-interactive");
  await expect(outlines).toHaveCount(1);
  const show = section.getByRole("button", {
    name: texts.fields.entries.showMap,
  });
  await show.click();
  await expect(outlines).toHaveCount(2);
  await show.click();
  await expect(outlines).toHaveCount(1);

  // Restore the first device's boundary.
  await section
    .getByRole("button", { name: texts.fields.entries.restore })
    .click();
  const dialog = page.getByRole("dialog", {
    name: texts.fields.entries.restoreTitle,
  });
  await dialog
    .getByRole("button", { name: texts.fields.entries.restore })
    .click();
  await expect(
    page.getByText(texts.fields.entries.restored.replace("{{number}}", "4")),
  ).toBeVisible();
  await expect(
    page
      .getByText(new RegExp(`^${texts.fields.detail.variantRestored}, `))
      .first(),
  ).toBeVisible();
  const restored = await second.eastEdge(id);
  expect(restored).toBeLessThan(widest);

  // The second device uploads its unchanged boundary again: it may have changed it back, so it is not applied.
  await second.fullUpload(id, fieldUpload("North", { side: 150 }));
  await page.reload();
  const attentionTitle = texts.fields.entries.attentionTitle.replace(
    "{{device}}",
    "Second tractor",
  );
  await expect(section).toContainText(attentionTitle);
  await section
    .getByRole("button", { name: texts.fields.entries.apply })
    .click();
  await page
    .getByRole("dialog", { name: texts.fields.entries.applyTitle })
    .getByRole("button", { name: texts.fields.entries.apply })
    .click();
  await expect(
    page.getByText(texts.fields.entries.applied.replace("{{number}}", "5")),
  ).toBeVisible();
  await expect(section).toHaveCount(0);
  expect(await first.eastEdge(id)).toBeCloseTo(widest, 9);
  await agOpenGps.dispose();
});
