import { agOpenGpsDevice, createDevice, fieldUpload } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("a conflict is counted on every page and resolved per part, and devices download the choice (CON-04, CON-05, UI-03)", async ({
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
  // The first device creates the field, and the second downloads it. Then both change the boundary: the first with a
  // full upload, the second, which does not know that change, with a change-only request of the development version.
  const id = crypto.randomUUID();
  await first.fullUpload(id, fieldUpload("North", { side: 100 }));
  await second.download(id);
  await first.fullUpload(id, fieldUpload("North", { side: 120 }));
  await second.patchBoundary(id, fieldUpload("North", { side: 150 }));
  const conflicting = await first.eastEdge(id);

  // The bell of every page counts the open conflict and leads to its resolution (UI-03).
  await page.goto("/devices");
  await page
    .getByRole("button", {
      name: texts.bell.count_one.replace("{{count}}", "1"),
    })
    .click();
  const bell = page.getByRole("dialog", { name: texts.bell.label });
  await expect(
    bell.getByRole("link", { name: new RegExp(`^North`) }),
  ).toHaveAttribute("href", /^\/fields\/[^/]+\/conflicts\/[^/]+$/);
  await page.keyboard.press("Escape");

  // The field list leads to the field, and the field page to the resolution.
  await page
    .getByRole("navigation", { name: texts.nav.label })
    .getByRole("link", { name: texts.nav.fields })
    .click();
  await page.getByRole("link", { name: "North", exact: true }).click();
  await page
    .getByRole("link", { name: texts.fields.conflicts.open, exact: true })
    .click();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.fields.conflicts.pageTitle,
    }),
  ).toBeVisible();

  // Both variants are on the map: the upload, and the other variant dashed (CON-04).
  const map = page.getByRole("region", {
    name: texts.fields.conflicts.mapLabel
      .replace("{{upload}}", "3")
      .replace("{{other}}", "2"),
  });
  await expect(map.locator("path.leaflet-interactive")).toHaveCount(2);

  // The user keeps the first device's boundary (CON-05).
  const boundary = page.getByRole("radiogroup", {
    name: texts.fields.parts.Boundary,
  });
  await boundary
    .getByRole("radio", {
      name: new RegExp(
        texts.fields.conflicts.variant
          .replace("{{number}}", "2")
          .replace("{{source}}", "Fendt 724")
          .replace(", {{time}}", ""),
      ),
    })
    .check();
  await page
    .getByRole("button", { name: texts.fields.conflicts.resolve })
    .click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText(texts.fields.detail.restoreAction);
  await dialog
    .getByRole("button", { name: texts.fields.conflicts.resolve })
    .click();

  await expect(
    page.getByText(texts.fields.conflicts.resolved.replace("{{number}}", "4")),
  ).toBeVisible();
  // Back on the field page, which no longer shows the conflict.
  await expect(
    page.getByRole("heading", { level: 1, name: "North" }),
  ).toBeVisible();

  await expect(
    page.getByText(new RegExp(`^${texts.fields.detail.resolution}, `)),
  ).toBeVisible();

  // The count is gone from the bell.
  await expect(
    page.getByRole("button", { name: texts.bell.label, exact: true }),
  ).toBeVisible();

  // The devices' next download has the chosen, smaller boundary.
  expect(await second.eastEdge(id)).toBeLessThan(conflicting);
  await agOpenGps.dispose();
});
