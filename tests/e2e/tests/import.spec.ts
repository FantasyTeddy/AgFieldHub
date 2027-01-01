import type { Page } from "@playwright/test";
import { enter, expect, test, type Texts } from "./fixtures.ts";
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
  for (const column of ["FARM Hill Farm", "NUMBER 12"]) {
    await page.getByRole("button", { name: texts.import.names.add }).click();
    await page.getByRole("menuitem", { name: column }).click();
  }
  await expect(
    page.getByText("Hill Farm-12 (1), Hill Farm-12 (2), Lake Farm-3"),
  ).toBeVisible();
  await expect(row(page, "Lake Farm-3")).toBeChecked();

  // The cursor goes on behind the last column, except on touch screens, where the keyboard would cover the list.
  if (!(await page.evaluate(() => matchMedia("(pointer: coarse)").matches))) {
    await expect(
      page.getByRole("textbox", {
        name: texts.import.names.text.replace("{{number}}", "3"),
      }),
    ).toBeFocused();
  }

  // A click on the map highlights the row, and selects nothing.
  await page.locator("path.leaflet-interactive").last().click();
  await expect(page.locator("li[aria-current]")).toContainText("Lake Farm-3");
  await expect(page.getByRole("checkbox", { checked: true })).toHaveCount(4);

  // From the list, too: the row has the buttons for the name and the values.
  await page
    .getByRole("listitem")
    .filter({ hasText: "Hill Farm-12 (2)" })
    .getByRole("button")
    .first()
    .click();
  await page.getByRole("button", { name: texts.import.showValues }).click();
  await expect(page.getByRole("dialog").getByRole("row").nth(1)).toContainText(
    "Hill Farm-12 (2)",
  );
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.app.close })
    .click();

  // Only the fields of one farm are imported.
  await page
    .getByRole("button", { name: texts.import.filter.title, exact: true })
    .click();
  const filter = page.getByRole("dialog", { name: texts.import.filter.window });
  await filter.getByRole("button", { name: "FARM" }).click();
  await page
    .getByRole("dialog", { name: "FARM" })
    .getByRole("checkbox", { name: "Hill Farm" })
    .check();
  await expect(filter.getByRole("row")).toHaveCount(3);
  await page.keyboard.press("Escape");
  await filter
    .getByRole("button", {
      name: texts.import.filter.show_other.replace("{{count, number}}", "2"),
    })
    .click();
  await expect(row(page, "Lake Farm-3")).toBeHidden();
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

test("a click that ends the change of a name counts (IO-08)", async ({
  loggedIn: page,
  texts,
}) => {
  await choose(page, texts);
  const rows = page.locator("li[id^=area-]");
  const rename = async (name: string) => {
    await page.getByRole("button", { name: texts.import.rename }).click();
    await enter(
      page.getByRole("textbox", { name: texts.import.name, exact: true }),
      name,
    );
  };
  await rows.nth(0).getByRole("button").first().click();
  await rename("Home");

  // The buttons of the first row come back, and move the second one.
  const tick = rows.nth(1).getByRole("checkbox");
  await expect(tick).toBeChecked();
  await tick.click({ delay: 100 });
  await expect(tick).not.toBeChecked();
  await expect(row(page, "Home")).toBeVisible();

  // The map is drawn again with the new name.
  await rename("Yard");
  await page.locator("path.leaflet-interactive").last().click({ delay: 100 });
  await expect(rows.nth(2)).toHaveAttribute("aria-current", "true");
  await expect(row(page, "Yard")).toBeVisible();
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
