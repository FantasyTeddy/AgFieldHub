import { agOpenGpsDevice, createDevice, fieldUpload } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("a notice's replaced variant is restored and an attention entry applied, and devices download them (CON-06)", async ({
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
  const notice = page.getByRole("region", {
    name: texts.fields.entries.noticeTitleOf
      .replace("{{device}}", "Second tractor")
      .replace("{{other}}", "Fendt 724"),
  });
  await expect(notice).toBeVisible();

  // The replaced variant on the map, dashed beside the field.
  const outlines = page
    .getByRole("region", {
      name: texts.fields.detail.mapLabel.replace("{{name}}", "North"),
    })
    .locator("path.leaflet-interactive");
  await expect(outlines).toHaveCount(2);
  // The card covers neither of them.
  await expect
    .poll(async () => {
      const card = await notice.boundingBox();
      const field = await outlines.first().boundingBox();
      return (
        card !== null &&
        field !== null &&
        // On phones, the card is in the page below the map.
        (field.y >= card.y + card.height || field.y + field.height <= card.y)
      );
    })
    .toBe(true);

  // A phone held sideways and other low windows: the buttons can be reached, and the field stays in view.
  const size = page.viewportSize();
  for (const low of [
    { width: 844, height: 390 },
    { width: 740, height: 360 },
  ]) {
    await page.setViewportSize(low);
    await notice
      .getByRole("button", { name: texts.fields.entries.restore })
      .click({ trial: true });
    await expect
      .poll(async () => (await outlines.first().boundingBox())?.width ?? 0)
      .toBeLessThan(low.width);
  }
  if (size !== null) {
    await page.setViewportSize(size);
  }

  // Restore the first device's boundary.
  await notice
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
      .getByText(
        new RegExp(
          `^${texts.fields.detail.by.variantRestored.replace("{{person}}", user.name)}, `,
        ),
      )
      .first(),
  ).toBeVisible();
  const restored = await second.eastEdge(id);
  expect(restored).toBeLessThan(widest);

  // The second device uploads its unchanged boundary again: it may have changed it back, so it is not applied.
  await second.fullUpload(id, fieldUpload("North", { side: 150 }));
  await page.reload();
  const attention = page.getByRole("region", {
    name: texts.fields.entries.attentionTitle.replace(
      "{{device}}",
      "Second tractor",
    ),
  });
  await attention
    .getByRole("button", { name: texts.fields.entries.apply })
    .click();
  await page
    .getByRole("dialog", { name: texts.fields.entries.applyTitle })
    .getByRole("button", { name: texts.fields.entries.apply })
    .click();
  await expect(
    page.getByText(texts.fields.entries.applied.replace("{{number}}", "5")),
  ).toBeVisible();
  await expect(attention).toHaveCount(0);
  expect(await first.eastEdge(id)).toBeCloseTo(widest, 9);
  await agOpenGps.dispose();
});
