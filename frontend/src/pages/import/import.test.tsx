import {
  act,
  fireEvent,
  screen,
  waitFor,
  within,
} from "@testing-library/react";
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
    onSelectNone,
    highlighted,
    goTo,
  }: {
    fields?: {
      id: string;
      name: string;
      unselected?: boolean;
      beside?: boolean;
    }[];
    onSelect?: (id: string) => void;
    onSelectNone?: () => void;
    highlighted?: string | null;
    goTo?: { id: string | null };
  }) => (
    <section aria-label="map">
      {fields.map(({ id, name, unselected, beside }) => (
        <button key={id} type="button" onClick={() => onSelect?.(id)}>
          {`${name} on map${unselected ? ", not selected" : ""}${beside ? ", beside" : ""}${id === highlighted ? ", highlighted" : ""}`}
        </button>
      ))}
      <button type="button" onClick={onSelectNone}>
        beside all fields
      </button>
      <span>{`Map at ${goTo === undefined ? "start" : (goTo.id ?? "all")}`}</span>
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

let answer: (path: string) => FakeResponse | undefined | Promise<FakeResponse>;
let requests: ReturnType<typeof fakeServer>;
let fields: unknown[];
/** The list of the fields cannot be loaded. */
let listFails: boolean;

beforeEach(async () => {
  // Vitest cannot send the files of jsdom, so the page gets the classes of Node.
  const form = await new Response(new URLSearchParams()).formData();
  vi.stubGlobal("FormData", form.constructor);
  vi.stubGlobal(
    "File",
    (await vi.importActual<{ File: typeof File }>("node:buffer")).File,
  );
  fields = [];
  listFails = false;
  answer = (path) =>
    path.endsWith("/import/read")
      ? { body: preview }
      : path.endsWith("/import")
        ? { body: { fieldIds: ["n1"] } }
        : undefined;
  requests = fakeServer(({ method, path }) => {
    if (listFails && path.endsWith("/fields")) {
      throw new TypeError("Failed to fetch");
    }
    return (
      (method === "POST" ? answer(path) : undefined) ??
      (path.endsWith("/fields")
        ? { body: fields }
        : path === "/app/api/session"
          ? { body: { account: testAccount } }
          : { body: {} })
    );
  });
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

/** Adds a column to the names. */
async function addColumn(
  user: ReturnType<typeof userEvent.setup>,
  name: RegExp | string,
) {
  await user.click(await screen.findByRole("button", { name: "Add column" }));
  await user.click(await screen.findByRole("menuitem", { name }));
}

/** Opens the filter with the values of a column. */
async function openFilter(
  user: ReturnType<typeof userEvent.setup>,
  column: string,
) {
  await user.click(await screen.findByRole("button", { name: "Filter" }));
  const dialog = await screen.findByRole("dialog", {
    name: "Fields in the file",
  });
  await user.click(within(dialog).getByRole("button", { name: column }));
  return dialog;
}

const checkbox = (name: string) => screen.findByRole("checkbox", { name });
/** The row without its tick. */
const rowButton = async (name: string) => {
  const row = (await checkbox(name)).closest("li");
  return within(row!).getByRole("button", { name: new RegExp(`^${name}`) });
};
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
    const user = await chooseFile();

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

    await user.click(await checkbox("Field 2"));
    await user.click(screen.getByRole("button", { name: "Import 2 fields" }));

    expect(await screen.findByText("2 fields imported.")).toBeVisible();
    expect(sentFields()).toEqual([
      { row: 1, part: 1, name: "Field 1" },
      { row: 3, part: 1, name: "Field 3" },
    ]);
  });

  it("highlights a field that is clicked on the map, without selecting it", async () => {
    const user = await chooseFile();
    const row = (await checkbox("Field 2")).closest("li");
    await user.click(screen.getByRole("button", { name: "Field 2 on map" }));
    expect(row).toHaveAttribute("aria-current", "true");
    expect(screen.getByText("Field 2 on map, highlighted")).toBeVisible();
    expect(screen.getByText("3 of 6 fields selected")).toBeVisible();

    await user.click(screen.getByText("Field 1 on map"));
    expect(row).not.toHaveAttribute("aria-current");
    await user.click(screen.getByText("Field 1 on map, highlighted"));
    expect(screen.queryByText(/highlighted/)).toBeNull();

    await user.click(screen.getByText("Field 2 on map"));
    await user.click(screen.getByText("beside all fields"));
    expect(screen.queryByText(/highlighted/)).toBeNull();
    expect(screen.getByText("3 of 6 fields selected")).toBeVisible();
  });

  it("highlights a field from the list, on the map too, without selecting it", async () => {
    const user = await chooseFile();
    expect(await rowButton("Field 2")).toHaveAttribute("aria-pressed", "false");
    expect(screen.queryByRole("button", { name: "Change name" })).toBeNull();
    await user.click(await rowButton("Field 2"));
    expect(screen.getByText("Field 2 on map, highlighted")).toBeVisible();
    // The map goes to the field, by its place in the file.
    expect(screen.getByText("Map at 1")).toBeVisible();
    expect(await rowButton("Field 2")).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByText("3 of 6 fields selected")).toBeVisible();

    // A click on the map leaves the map where it is, and only one row has the buttons.
    await user.click(screen.getByText("Field 1 on map"));
    expect(screen.getByText("Map at 1")).toBeVisible();
    expect(screen.getAllByRole("button", { name: "Change name" })).toHaveLength(
      1,
    );

    await user.click(await rowButton("Field 1"));
    expect(screen.queryByText(/highlighted/)).toBeNull();
    expect(screen.getByText("Map at all")).toBeVisible();
  });

  it("shows the values of a highlighted field, and returns to its row", async () => {
    const user = await chooseFile();
    await user.click(await rowButton("Field 3"));
    await user.click(screen.getByRole("button", { name: "Show values" }));
    const dialog = await screen.findByRole("dialog", {
      name: "Fields in the file",
    });
    expect(within(dialog).getAllByRole("row")[1]).toHaveTextContent(
      "Field 3Lake Farm3/4",
    );
    await user.click(within(dialog).getByRole("button", { name: "Close" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(screen.getByRole("button", { name: "Show values" })).toHaveFocus();

    // The filter leaves this field out, so the focus goes to the filter.
    await user.click(screen.getByRole("button", { name: "Show values" }));
    const again = await screen.findByRole("dialog", {
      name: "Fields in the file",
    });
    await user.click(within(again).getByRole("button", { name: "FARM" }));
    await user.click(await screen.findByRole("checkbox", { name: /^Hill/ }));
    await user.click(
      within(again).getByRole("button", { name: "Show 2 fields" }),
    );
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(screen.getByRole("button", { name: "Filter" })).toHaveFocus();
  });

  it("puts all names together from columns and text, in the list and on the map", async () => {
    const user = await chooseFile();
    expect(
      await screen.findByText("Field 1, Field 2, Field 3, …"),
    ).toBeVisible();
    await addColumn(user, "FARM Hill Farm, Lake Farm, Moor Farm");
    await user.click(screen.getByRole("button", { name: "Add column" }));
    // Neither a column without values is offered, nor one that is in the names already.
    expect(
      (await screen.findAllByRole("menuitem")).map((item) => item.textContent),
    ).toEqual(["NUMBER 12, 3/4, 5, 6, …"]);
    await user.click(screen.getByRole("menuitem"));
    expect(await checkbox("Lake Farm-3-4")).toBeChecked();
    expect(screen.getByText("Lake Farm-3-4 on map")).toBeVisible();
    expect(await checkbox("Hill Farm-12 (1)")).toBeChecked();
    expect(screen.getByText(/^2 fields would have a name/)).toBeVisible();
    expect(screen.queryByRole("button", { name: "Add column" })).toBeNull();

    await user.click(screen.getByRole("button", { name: "Remove NUMBER" }));
    await user.type(screen.getByRole("textbox", { name: "Text 2" }), " north");
    expect(await checkbox("Hill Farm north (1)")).toBeChecked();
  });

  it("keeps a single name when the names are put together differently", async () => {
    const user = await chooseFile();
    await user.click(await rowButton("Field 2"));
    await user.click(screen.getByRole("button", { name: "Change name" }));
    const input = await screen.findByRole("textbox", { name: "Name" });
    await user.clear(input);
    await user.type(input, "Home: field{Enter}");
    expect(await checkbox("Home- field")).toBeChecked();
    expect(screen.getByText("Instead of Field 2")).toBeVisible();
    expect(screen.getByRole("button", { name: "Change name" })).toHaveFocus();

    await addColumn(user, /^FARM/);
    expect(await checkbox("Hill Farm")).toBeChecked();
    expect(await checkbox("Home- field")).toBeChecked();
    expect(screen.getByText("Instead of Hill Farm")).toBeVisible();
  });

  it("offers no columns and no filter if the file has nothing that tells fields apart", async () => {
    const { areas } = preview;
    answer = () => ({
      body: {
        ...preview,
        columns: ["NOTHING", "YEAR"],
        areas: areas.map((one) => ({ ...one, values: [" ", "2026"] })),
      },
    });
    await chooseFile();
    expect(await checkbox("Field 1")).toBeChecked();
    expect(screen.queryByRole("button", { name: "Add column" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Filter" })).toBeNull();
  });

  it("offers the columns of a file with a single field for its name", async () => {
    answer = () => ({
      body: { ...preview, areas: preview.areas.slice(0, 1), faults: [] },
    });
    const user = await chooseFile();
    await addColumn(user, /^FARM/);
    expect(await checkbox("Hill Farm")).toBeChecked();
    expect(screen.queryByRole("button", { name: "Filter" })).toBeNull();
  });

  it("shows the fields of the file in the filter, the highlighted one first", async () => {
    const user = await chooseFile();
    await user.click(await screen.findByText("Field 3 on map"));
    await user.click(screen.getByRole("button", { name: "Filter" }));
    const dialog = await screen.findByRole("dialog", {
      name: "Fields in the file",
    });
    const rows = () =>
      within(dialog)
        .getAllByRole("row")
        .map((row) =>
          Array.from(row.querySelectorAll("th, td"))
            .map((cell) => cell.textContent?.trim())
            .join("|"),
        );
    expect(rows().slice(0, 3)).toEqual([
      "Field|FARM|NUMBER",
      "Field 3|Lake Farm|3/4",
      "Field 4|Lake Farm|5",
    ]);
    expect(rows()).toHaveLength(7);

    await user.click(within(dialog).getByRole("button", { name: "FARM" }));
    await user.click(await screen.findByRole("checkbox", { name: /^Hill/ }));
    // The highlighted field does not fit, so it is not shown.
    expect(rows().slice(1)).toEqual([
      "Field 1|Hill Farm|12",
      "Field 2|Hill Farm|12",
    ]);
    // Escape closes the values first, then the window.
    await user.keyboard("{Escape}");
    await waitFor(() =>
      expect(
        screen.queryByRole("checkbox", { name: /^Hill Farm 2/ }),
      ).toBeNull(),
    );
    expect(dialog).toBeVisible();
    expect(
      within(dialog).getByRole("button", { name: "FARM, filtered" }),
    ).toHaveFocus();
    await user.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    await waitFor(() => expect(rowNames()).toEqual(["Field 1", "Field 2"]));
  });

  it("filters by a column, and keeps the ticks of what is left out", async () => {
    const user = await chooseFile();
    const dialog = await openFilter(user, "FARM");
    // Without a filter, there is nothing to show.
    expect(within(dialog).getByText("Close")).toBeVisible();
    await user.click(
      await screen.findByRole("checkbox", { name: /Hill Farm/ }),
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
    const user = await chooseFile();
    const dialog = await openFilter(user, "FARM");
    await user.click(
      await screen.findByRole("checkbox", { name: /Moor Farm/ }),
    );
    await user.click(
      within(dialog).getByRole("button", { name: "Show 2 fields" }),
    );
    // Field 5 repeats a boundary, but the first one is left out, as with several years in one file.
    expect(await checkbox("Field 5")).toBeChecked();
    expect(screen.queryByText(/^Same boundary/)).toBeNull();

    expect(screen.getByText("Field 5 on map")).toBeVisible();
    expect(screen.queryByText("Field 1 on map")).toBeNull();
    await addColumn(user, "FARM Moor Farm");
    // One field is ticked, so no name occurs twice.
    expect(screen.queryByText(/would have a name/)).toBeNull();
    await user.click(screen.getByRole("button", { name: "Import 1 field" }));
    expect(await screen.findByText("1 field imported.")).toBeVisible();
    expect(sentFields()).toEqual([{ row: 5, part: 1, name: "Moor Farm" }]);
  });

  it("finds fields by names and values, without changing what is imported", async () => {
    const user = await chooseFile();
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
    const user = await chooseFile();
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

  it("looks for the fields before it imports again, if it could not look before", async () => {
    const user = await chooseFile();
    await checkbox("Field 1");
    let online = false;
    answer = (path) => {
      if (!online) {
        // The server stores them, but nothing comes back.
        fields = ["Field 1", "Field 2", "Field 3"].map((name, index) => ({
          id: `n${index}`,
          name,
          boundary,
          area: 1,
        }));
        listFails = true;
        throw new TypeError("Failed to fetch");
      }
      return path.endsWith("/import") ? { body: { fieldIds: [] } } : undefined;
    };
    const imports = () =>
      requests.filter(({ path }) => path.endsWith("/import"));
    const button = screen.getByRole("button", { name: "Import 3 fields" });
    await user.click(button);
    await screen.findByText(
      "The server cannot be reached. Check the connection and try again.",
    );
    // Still without the list, nothing is sent.
    await user.click(button);
    await waitFor(() => expect(button).toBeEnabled());
    expect(imports()).toHaveLength(1);
    online = true;
    listFails = false;
    await user.click(button);
    expect(await screen.findByText("3 fields imported.")).toBeVisible();
    expect(imports()).toHaveLength(1);
  });

  it("imports the names as typed, directly after the last key", async () => {
    const user = await chooseFile();
    await addColumn(user, /^FARM/);
    const input = screen.getByRole("textbox", { name: "Text 2" });
    const button = screen.getByRole("button", { name: /^Import/ });
    // Both in one go, before React shows the names that follow.
    act(() => {
      fireEvent.change(input, { target: { value: " north" } });
      fireEvent.click(button);
    });
    expect(await screen.findByText("3 fields imported.")).toBeVisible();
    expect(sentFields()).toEqual([
      { row: 1, part: 1, name: "Hill Farm north (1)" },
      { row: 2, part: 1, name: "Hill Farm north (2)" },
      { row: 3, part: 1, name: "Lake Farm north" },
    ]);
  });

  it("reads the same file again after it was refused", async () => {
    answer = () => ({ status: 400, body: { code: "ImportNotReadable" } });
    await chooseFile();
    await screen.findByRole("alert");
    // The browser reports no change for a file that is still in the input.
    expect(
      document.querySelector<HTMLInputElement>("input[type=file]")!.value,
    ).toBe("");
  });

  it.each([
    [200, "3 fields imported."],
    [500, "Something went wrong. Please try again."],
  ])(
    "tells who left the page how the import ended (%i), and leaves them there",
    async (status, message) => {
      const user = await chooseFile();
      await checkbox("Field 1");
      let finish = () => {};
      const held = new Promise<void>((resolve) => {
        finish = resolve;
      });
      answer = async () => {
        await held;
        return { status, body: {} };
      };
      await user.click(screen.getByRole("button", { name: "Import 3 fields" }));
      expect(screen.getByRole("button", { name: "Other file" })).toBeDisabled();
      await user.click(screen.getByRole("link", { name: "Overview" }));
      await waitFor(() =>
        expect(
          screen.queryByRole("heading", { name: "Import fields" }),
        ).toBeNull(),
      );
      finish();
      expect(await screen.findByText(message)).toBeVisible();
      expect(screen.getByRole("link", { name: "Overview" })).toHaveAttribute(
        "aria-current",
        "page",
      );
    },
  );

  it("saves a name only after the click that ends the change, so that the click counts", async () => {
    const user = await chooseFile();
    await user.click(await rowButton("Field 1"));
    await user.click(screen.getByRole("button", { name: "Change name" }));
    const input = await screen.findByRole("textbox", { name: "Name" });
    await user.clear(input);
    await user.type(input, "Home");
    const tick = await checkbox("Field 2");
    await user.pointer({ keys: "[MouseLeft>]", target: tick });
    expect(input).toBeInTheDocument();
    await user.pointer({ keys: "[/MouseLeft]", target: tick });
    expect(await checkbox("Home")).toBeChecked();
    expect(tick).not.toBeChecked();

    // Elsewhere, it is saved at once: the import has the new name.
    await user.click(screen.getByRole("button", { name: "Change name" }));
    await user.clear(screen.getByRole("textbox", { name: "Name" }));
    await user.type(screen.getByRole("textbox", { name: "Name" }), "Yard");
    await user.click(screen.getByRole("button", { name: "Import 2 fields" }));
    expect(await screen.findByText("2 fields imported.")).toBeVisible();
    expect(sentFields()).toEqual([
      { row: 1, part: 1, name: "Yard" },
      { row: 3, part: 1, name: "Field 3" },
    ]);
  });

  it("keeps the focus in the window when a filter is removed", async () => {
    const user = await chooseFile();
    const dialog = await openFilter(user, "FARM");
    await user.click(await screen.findByRole("checkbox", { name: /^Hill/ }));
    await user.click(
      within(dialog).getByRole("button", { name: "Remove filter" }),
    );
    expect(within(dialog).getByRole("button", { name: "Close" })).toHaveFocus();
  });

  it("keeps the choices when the import fails", async () => {
    const user = await chooseFile();
    await checkbox("Field 1");
    answer = () => ({ status: 500 });
    await user.click(screen.getByRole("button", { name: "Import 3 fields" }));
    expect(
      await screen.findByText("Something went wrong. Please try again."),
    ).toBeVisible();
    expect(await checkbox("Field 1")).toBeChecked();
  });
});
