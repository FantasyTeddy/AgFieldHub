import type { Page } from "@playwright/test";
import { expect, test, type Texts } from "./fixtures.ts";
import { shapefile } from "./shapefile.ts";

const file = {
  name: "fields_2026.zip",
  mimeType: "application/zip",
  buffer: shapefile(
    ["FARM", "NUMBER"],
    [
      {
        values: ["Hill Farm", "12"],
        parts: [{ east: 0, width: 100, height: 100 }],
      },
      {
        values: ["Hill Farm", "12"],
        parts: [{ east: 200, width: 100, height: 150 }],
      },
      {
        values: ["Lake Farm", "3"],
        parts: [{ east: 400, width: 120, height: 100 }],
      },
    ],
  ),
};

async function choose(page: Page, texts: Texts) {
  await page.goto("/fields");
  await page.getByRole("link", { name: texts.import.link }).click();
  await expect(
    page.getByRole("heading", { level: 1, name: texts.import.title }),
  ).toBeVisible();
  await page.locator("input[type=file]").setInputFiles(file);
}

/** The switches of Mantine cover their input; the label is what is clicked. */
const row = (page: Page, name: string) =>
  page.getByRole("checkbox", { name, exact: true });

test("fields are imported from a shapefile, with names from its columns and a filter (IO-07, IO-08)", async ({
  loggedIn: page,
  texts,
  user,
}) => {
  await choose(page, texts);

  // The names come from two columns. Equal ones get a number.
  await page.getByRole("button", { name: texts.import.names.title }).click();
  const names = page.getByRole("dialog");
  await names.getByRole("button", { name: "FARM", exact: true }).click();
  await names.getByRole("button", { name: "NUMBER", exact: true }).click();
  await expect(
    names.getByRole("rowheader", { name: "Hill Farm-12 (2)" }),
  ).toBeVisible();
  await names.getByRole("button", { name: texts.import.names.use }).click();
  await expect(names).toBeHidden();
  await expect(row(page, "Lake Farm-3")).toBeChecked();

  // Only one farm is shown; the field of the other one is deselected.
  await page
    .getByRole("button", { name: texts.import.filter.title, exact: true })
    .click();
  const filter = page.getByRole("dialog");
  await filter.getByRole("button", { name: "FARM" }).click();
  await filter.getByRole("checkbox", { name: "Hill Farm" }).check();
  await filter
    .getByRole("button", {
      name: texts.import.filter.show_other.replace("{{count, number}}", "2"),
    })
    .click();
  await expect(row(page, "Lake Farm-3")).toBeHidden();
  await page.getByRole("button", { name: texts.import.deselect }).click();
  await page
    .getByRole("button", {
      name: texts.import.actionCount_other.replace("{{count, number}}", "2"),
    })
    .click();

  await expect(
    page.getByText(texts.import.done_other.replace("{{count, number}}", "2")),
  ).toBeVisible();
  await expect(page.getByRole("link", { name: "Lake Farm-3" })).toBeHidden();
  await page.getByRole("link", { name: "Hill Farm-12 (1)" }).click();
  await expect(
    page.getByText(
      texts.fields.detail.by.importedShapefile
        .replace("{{person}}", user.name)
        .replace("{{file}}", file.name),
    ),
  ).toBeVisible();

  // Importing again: what is there already is pointed out and not selected.
  await choose(page, texts);
  await expect(page.getByRole("checkbox", { checked: true })).toHaveCount(1);
  await expect(
    page.getByText(texts.import.sameAsExisting.split("<b>")[0].trim()),
  ).toHaveCount(2);
});

test("a file that is no shapefile is refused with the reason (IO-07)", async ({
  loggedIn: page,
  texts,
}) => {
  await page.goto("/fields/import");
  await page.locator("input[type=file]").setInputFiles({
    name: "notes.zip",
    mimeType: "application/zip",
    buffer: Buffer.from("no zip"),
  });
  await expect(page.getByText(texts.errors.ImportNotReadable)).toBeVisible();
});
