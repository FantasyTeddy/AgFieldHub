import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import type { ImportArea, ImportPreview } from "../../api/import.ts";
import {
  fakeServer,
  renderAt,
  testAccount,
  type FakeResponse,
} from "../../test/render.tsx";

// Leaflet needs a real layout; the end-to-end tests cover the map.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({
    fields = [],
    onSelect,
  }: {
    fields?: {
      id: string;
      name: string;
      unselected?: boolean;
      beside?: boolean;
    }[];
    onSelect?: (id: string) => void;
  }) => (
    <section aria-label="map">
      {fields.map(({ id, name, unselected, beside }) => (
        <button key={id} type="button" onClick={() => onSelect?.(id)}>
          {`${name} on map${unselected ? ", not selected" : ""}${beside ? ", beside" : ""}`}
        </button>
      ))}
    </section>
  ),
}));

const boundary = {
  outer: [
    { lat: 47, lon: 8 },
    { lat: 47, lon: 8.001 },
    { lat: 47.001, lon: 8.001 },
  ],
  holes: [],
};

const area = (row: number, values: string[], more = {}): ImportArea => ({
  row,
  part: 1,
  parts: 1,
  values,
  boundary,
  area: 12_000,
  tiny: false,
  sameAs: null,
  existing: null,
  ...more,
});

const hill = { id: "f1", name: "Hill" };

const preview: ImportPreview = {
  format: "shapefile",
  columns: ["FARM", "NUMBER", "NOTHING"],
  areas: [
    area(1, ["Hill Farm", "12", ""]),
    area(2, ["Hill Farm", "12", ""]),
    area(3, ["Lake Farm", "3/4", ""]),
    area(4, ["Lake Farm", "5", ""], { existing: hill }),
    area(5, ["Moor Farm", "6", ""], { sameAs: 0 }),
    area(6, ["Moor Farm", "7", ""], { part: 2, parts: 2, tiny: true }),
  ],
  faults: [{ row: 7, kind: "CrossesItself" }],
  datum: "NAD83",
};

let answer: (path: string) => FakeResponse | undefined;
let requests: ReturnType<typeof fakeServer>;
let fields: unknown[];

beforeEach(async () => {
  // Vitest cannot send the files of jsdom, so the page gets the classes of Node.
  const form = await new Response(new URLSearchParams()).formData();
  vi.stubGlobal("FormData", form.constructor);
  vi.stubGlobal(
    "File",
    (await vi.importActual<{ File: typeof File }>("node:buffer")).File,
  );
  fields = [];
  answer = (path) =>
    path.endsWith("/import/read")
      ? { body: preview }
      : path.endsWith("/import")
        ? { body: { fieldIds: ["n1"] } }
        : undefined;
  requests = fakeServer(
    ({ method, path }) =>
      (method === "POST" ? answer(path) : undefined) ??
      (path.endsWith("/fields")
        ? { body: fields }
        : path === "/app/api/session"
          ? { body: { account: testAccount } }
          : { body: {} }),
  );
});

async function chooseFile(file = new File(["zip"], "fields.zip")) {
  const user = userEvent.setup({ applyAccept: false });
  const { container } = renderAt("/fields/import", <App />);
  await screen.findByRole("button", { name: "Choose file" });
  await user.upload(
    container.querySelector<HTMLElement>("input[type=file]")!,
    file,
  );
  return user;
}

/** Goes on to the fields, with their numbers as names. */
async function chooseFields() {
  const user = await chooseFile();
  await user.click(
    await screen.findByRole("button", { name: "Continue without names" }),
  );
  return user;
}

const checkbox = (name: string) => screen.findByRole("checkbox", { name });
const rowNames = () =>
  within(screen.getByRole("list", { name: "Fields in the file" }))
    .getAllByRole("checkbox")
    .map((element) => element.getAttribute("aria-label"));

/** The names sent with the import. */
const sentFields = () => {
  const body = requests.find(({ path }) => path.endsWith("/import"))?.body;
  const text = /name="fields"\r\n\r\n(.*)\r\n/.exec(String(body))?.[1];
  return JSON.parse(text ?? "null") as unknown;
};

describe("import", () => {
  it("selects new areas only, points the others out, and imports what is selected", async () => {
    const user = await chooseFields();

    expect(await checkbox("Field 1")).toBeChecked();
    expect(await checkbox("Field 4")).not.toBeChecked();
    // What is in the farm comes first, and a repeated boundary directly after its first.
    expect(rowNames()).toEqual([
      "Field 4",
      "Field 1",
      "Field 5",
      "Field 2",
      "Field 3",
      "Field 6",
    ]);
    expect(await checkbox("Field 5")).not.toBeChecked();
    expect(await checkbox("Field 6")).not.toBeChecked();
    expect(screen.getByText("3 of 6 fields selected")).toBeVisible();
    expect(screen.getByText("Part 2 of 2, smaller than 50 m²")).toBeVisible();
    expect(
      screen.getByText("The positions in this file use NAD83."),
    ).toBeVisible();
    expect(screen.getByText("1 field cannot be imported")).toBeVisible();

    // The map selects as well.
    await user.click(screen.getByRole("button", { name: "Field 2 on map" }));
    expect(await checkbox("Field 2")).not.toBeChecked();
    await user.click(screen.getByRole("button", { name: "Import 2 fields" }));

    expect(await screen.findByText("2 fields imported.")).toBeVisible();
    expect(sentFields()).toEqual([
      { row: 1, part: 1, name: "Field 1" },
      { row: 3, part: 1, name: "Field 3" },
    ]);
  });

  it("puts all names together from columns and text first, and shows them on the map", async () => {
    const user = await chooseFile();
    expect(
      await screen.findByText("What should the fields be called?"),
    ).toBeVisible();
    // This step is only about the names.
    expect(screen.queryByRole("checkbox")).toBeNull();
    expect(screen.getByText("Field 4 on map")).toBeVisible();
    expect(screen.getByText("Field 1, Field 2, Field 3, …")).toBeVisible();
    // A column without values is not offered.
    expect(screen.queryByRole("button", { name: /^NOTHING/ })).toBeNull();

    await user.click(
      screen.getByRole("button", {
        name: "FARM Hill Farm, Lake Farm, Moor Farm",
      }),
    );
    await user.click(screen.getByRole("button", { name: /^NUMBER/ }));
    expect(await screen.findByText("Lake Farm-3-4 on map")).toBeVisible();
    expect(screen.getByText(/^2 fields would have a name/)).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Remove NUMBER" }));
    await user.click(screen.getByRole("button", { name: /^NUMBER/ }));
    await user.click(screen.getByRole("button", { name: "Continue" }));

    expect(await checkbox("Hill Farm-12 (1)")).toBeChecked();
    expect(await checkbox("Lake Farm-3-4")).toBeChecked();
    expect(screen.getByRole("heading", { level: 1 })).toHaveFocus();
  });

  it("keeps the ticks, the filter and single names when the user goes back to the names", async () => {
    const user = await chooseFields();
    await user.click(await screen.findByText("Field 2"));
    const input = await screen.findByRole("textbox", { name: "Name" });
    await user.clear(input);
    await user.type(input, "Home: field{Enter}");
    expect(await checkbox("Home- field")).toBeChecked();
    expect(screen.getByText("Instead of Field 2")).toBeVisible();
    await user.click(await checkbox("Field 3"));

    await user.click(screen.getByRole("button", { name: "Back" }));
    // What was not ticked shows like the others here, and a click on it does nothing.
    await user.click(await screen.findByText("Field 3 on map"));
    await user.click(screen.getByRole("button", { name: /^FARM/ }));
    await user.click(screen.getByRole("button", { name: "Continue" }));
    expect(await checkbox("Home- field")).toBeChecked();
    expect(await checkbox("Hill Farm")).toBeChecked();
    expect(screen.getByText("2 of 6 fields selected")).toBeVisible();

    await user.click(screen.getByRole("button", { name: "1 Names" }));
    expect(
      await screen.findByRole("button", { name: "Remove FARM" }),
    ).toBeVisible();
  });

  it("has no step for the names if the file has no values for them", async () => {
    const { areas } = preview;
    answer = () => ({
      body: {
        ...preview,
        columns: ["NOTHING"],
        areas: areas.map((one) => ({ ...one, values: [" "] })),
      },
    });
    await chooseFile();
    expect(await checkbox("Field 1")).toBeChecked();
    expect(screen.queryByRole("list", { name: "Steps" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Back" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Filter" })).toBeNull();
  });

  it("filters by a column, and keeps the ticks of what is left out", async () => {
    const user = await chooseFields();
    await user.click(await screen.findByRole("button", { name: "Filter" }));
    const dialog = await screen.findByRole("dialog");
    // Without a filter, there is nothing to show.
    expect(within(dialog).getByRole("button", { name: "Close" })).toBeVisible();
    await user.click(within(dialog).getByRole("button", { name: /FARM/ }));
    await user.click(
      within(dialog).getByRole("checkbox", { name: /Hill Farm/ }),
    );
    await user.click(
      within(dialog).getByRole("button", { name: "Show 2 fields" }),
    );
    await waitFor(() => expect(rowNames()).toEqual(["Field 1", "Field 2"]));
    // What does not fit the filter is not imported, and has no number that others would need.
    expect(screen.getByText("2 of 2 fields selected")).toBeVisible();
    expect(
      screen.getByRole("button", { name: "Import 2 fields" }),
    ).toBeVisible();
    expect(screen.queryByText("Field 3 on map")).toBeNull();
    await user.click(await checkbox("Field 2"));

    await user.click(
      screen.getByRole("button", { name: "Remove filter FARM" }),
    );
    await waitFor(() => expect(rowNames()).toHaveLength(6));
    expect(await checkbox("Field 2")).not.toBeChecked();
    expect(await checkbox("Field 3")).toBeChecked();
  });

  it("names only what fits the filter, and imports only that", async () => {
    const user = await chooseFields();
    await user.click(await screen.findByRole("button", { name: "Filter" }));
    const dialog = await screen.findByRole("dialog");
    await user.click(within(dialog).getByRole("button", { name: /FARM/ }));
    await user.click(
      within(dialog).getByRole("checkbox", { name: /Moor Farm/ }),
    );
    await user.click(
      within(dialog).getByRole("button", { name: "Show 2 fields" }),
    );
    // Field 5 repeats a boundary, but the first one is left out, as with several years in one file.
    expect(await checkbox("Field 5")).toBeChecked();
    expect(screen.queryByText(/^Same boundary/)).toBeNull();

    await user.click(screen.getByRole("button", { name: "Back" }));
    expect(await screen.findByText("Field 5 on map")).toBeVisible();
    expect(screen.queryByText("Field 1 on map")).toBeNull();
    await user.click(screen.getByRole("button", { name: /^FARM/ }));
    // One field is ticked, so no name occurs twice.
    expect(screen.queryByText(/would have a name/)).toBeNull();
    await user.click(screen.getByRole("button", { name: "Continue" }));
    await user.click(screen.getByRole("button", { name: "Import 1 field" }));
    expect(await screen.findByText("1 field imported.")).toBeVisible();
    expect(sentFields()).toEqual([{ row: 5, part: 1, name: "Moor Farm" }]);
  });

  it("finds fields by names and values, without changing what is imported", async () => {
    const user = await chooseFields();
    await user.type(
      await screen.findByRole("textbox", { name: "Search names and values" }),
      "lake",
    );
    await waitFor(() => expect(rowNames()).toEqual(["Field 4", "Field 3"]));
    expect(screen.getAllByText("FARM: Lake Farm")).toHaveLength(2);
    expect(screen.getByText("3 of 6 fields selected")).toBeVisible();
    expect(screen.getByText("Field 1 on map")).toBeVisible();
    expect(
      screen.getByRole("button", { name: "Import 3 fields" }),
    ).toBeVisible();
    await user.click(
      screen.getByRole("checkbox", { name: "All 2 fields found" }),
    );
    expect(
      screen.getByRole("button", { name: "Import 4 fields" }),
    ).toBeVisible();
  });

  it.each([
    [".shp", "It holds the boundaries of the fields."],
    [".dbf", "It holds the names and other values of the fields."],
    [".prj", "Without it, the location of the fields is unknown."],
  ])("says what the missing %s file is needed for", async (detail, reason) => {
    answer = () => ({
      status: 400,
      body: { code: "ImportPartMissing", detail },
    });
    await chooseFile();
    expect(
      await screen.findByText(
        `The zip file contains no ${detail} file. ${reason}`,
      ),
    ).toBeVisible();
    expect(screen.getByRole("button", { name: "Choose file" })).toBeVisible();
  });

  it("does not send a file that is too large", async () => {
    const file = new File(["zip"], "fields.zip");
    Object.defineProperty(file, "size", { value: 10_000_001 });
    await chooseFile(file);
    expect(await screen.findByText(/^The file is too large\./)).toBeVisible();
    expect(requests.some(({ path }) => path.includes("/import"))).toBe(false);
  });

  it("does not import twice when only the answer is lost", async () => {
    const user = await chooseFields();
    await checkbox("Field 1");
    answer = () => {
      fields = ["Field 1", "Field 2", "Field 3"].map((name, index) => ({
        id: `n${index}`,
        name,
        boundary,
        area: 1,
      }));
      throw new TypeError("Failed to fetch");
    };
    await user.click(screen.getByRole("button", { name: "Import 3 fields" }));
    expect(await screen.findByText("3 fields imported.")).toBeVisible();
    expect(
      requests.filter(({ path }) => path.endsWith("/import")),
    ).toHaveLength(1);
  });

  it("keeps the choices when the import fails", async () => {
    const user = await chooseFields();
    await checkbox("Field 1");
    answer = () => ({ status: 500 });
    await user.click(screen.getByRole("button", { name: "Import 3 fields" }));
    expect(
      await screen.findByText("Something went wrong. Please try again."),
    ).toBeVisible();
    expect(await checkbox("Field 1")).toBeChecked();
  });
});
