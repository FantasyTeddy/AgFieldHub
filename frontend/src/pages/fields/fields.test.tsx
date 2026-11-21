import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import { fakeServer, renderAt, testAccount } from "../../test/render.tsx";

// Leaflet needs a real layout; the end-to-end tests cover the map. The test sees which fields it is given and how each
// is marked.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({
    label,
    fields,
  }: {
    label: string;
    fields?: { name: string; marker?: string }[];
  }) => (
    <section aria-label={label}>
      <ul>
        {(fields ?? []).map((field) => (
          <li
            key={field.name}
          >{`${field.name}: ${field.marker ?? "field"}`}</li>
        ))}
      </ul>
    </section>
  ),
}));

const square = {
  outer: [
    { lat: 47, lon: 8 },
    { lat: 47, lon: 8.001 },
    { lat: 47.001, lon: 8.001 },
    { lat: 47, lon: 8 },
  ],
  holes: [],
};

const north = {
  id: "0195a1b2-0000-7000-8000-0000000000f1",
  name: "North",
  boundary: square,
  area: 12_500,
  lastChangedAt: new Date(Date.now() - 2 * 3_600_000).toISOString(),
  openConflicts: 1,
  possibleDuplicates: ["0195a1b2-0000-7000-8000-0000000000f2"],
  openEntries: 0,
};
const northCopy = {
  ...north,
  id: "0195a1b2-0000-7000-8000-0000000000f2",
  name: "North copy",
  openConflicts: 0,
  possibleDuplicates: [north.id],
};

const state = {
  name: "North",
  origin: { lat: 47, lon: 8 },
  boundary: square,
  guidanceLines: [
    {
      name: "AB 1",
      type: "AB",
      points: [
        { lat: 47, lon: 8 },
        { lat: 47, lon: 8.001 },
      ],
    },
  ],
};

const detail = {
  id: north.id,
  state,
  area: 12_500,
  currentVersionId: "v2",
  createdAt: "2026-11-17T08:00:00+00:00",
  trashedAt: null,
  openConflicts: 0,
  history: [
    {
      deviceId: "d1",
      deviceName: "Fendt 724",
      versions: [
        {
          id: "v2",
          number: 2,
          createdAt: "2026-11-17T09:00:00+00:00",
          deviceId: "d1",
          deviceName: "Fendt 724",
          kind: "Upload",
          changes: [
            { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
          ],
        },
      ],
    },
    {
      deviceId: "d2",
      deviceName: null,
      versions: [
        {
          id: "v1",
          number: 1,
          createdAt: "2026-11-17T08:00:00+00:00",
          deviceId: "d2",
          deviceName: null,
          kind: "Upload",
          changes: [{ part: "Name", lineName: null, change: "Added" }],
        },
      ],
    },
  ],
};

describe("fields", () => {
  it("lists fields with area, status and possible duplicates (UI-04, VER-07, LANG-03)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? { body: [north, { ...northCopy, openEntries: 2 }] }
        : { body: { account: testAccount } },
    );

    renderAt("/fields", <App />);

    const table = await screen.findByRole("table");
    const rows = within(table)
      .getAllByRole("row")
      .filter((row) => within(row).queryByRole("link") !== null);
    expect(rows[0]).toHaveTextContent("North");
    expect(rows[0]).toHaveTextContent("1.25 ha");
    expect(rows[0]).toHaveTextContent("2 hours ago");
    expect(rows[0]).toHaveTextContent("Conflict");
    expect(rows[0]).toHaveTextContent("Possible duplicate of North copy");
    expect(rows[1]).not.toHaveTextContent("Conflict");
    expect(rows[1]).toHaveTextContent("To review");
    expect(screen.getByText("2 fields · 2.5 ha")).toBeInTheDocument();
    // The mark is explained wherever it is shown (UI-08).
    expect(
      screen.getByText(/marked as possible duplicates/),
    ).toBeInTheDocument();
  });

  it("marks the fields on the map by what they need, in the order of the dashboard (UI-04)", async () => {
    const field = (index: number, name: string, extra: object) => ({
      ...northCopy,
      id: `0195a1b2-0000-7000-8000-0000000000c${index}`,
      name,
      possibleDuplicates: [],
      ...extra,
    });
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? {
            body: [
              // A conflict counts more than entries, entries more than a possible duplicate.
              field(1, "Hill", {
                openConflicts: 1,
                openEntries: 1,
                possibleDuplicates: [north.id],
              }),
              field(2, "Brook", {
                openEntries: 1,
                possibleDuplicates: [north.id],
              }),
              field(3, "Copy", { possibleDuplicates: [north.id] }),
              field(4, "Meadow", {}),
            ],
          }
        : { body: { account: testAccount } },
    );
    renderAt("/fields", <App />);

    await userEvent.click(await screen.findByText("Map"));

    const map = await screen.findByRole("region", {
      name: "Map of all fields",
    });
    expect(
      within(map)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      "Brook: review",
      "Copy: duplicate",
      "Hill: conflict",
      "Meadow: field",
    ]);
    expect(
      screen.getByText("To review", { selector: "li *" }),
    ).toBeInTheDocument();
  });

  it("shows the fields in conflict first, the others by name with numbers by value (UI-04, LANG-03)", async () => {
    const field = (index: number, name: string, openConflicts = 0) => ({
      ...northCopy,
      id: `0195a1b2-0000-7000-8000-0000000000a${index}`,
      name,
      openConflicts,
      possibleDuplicates: [],
    });
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? {
            body: [
              field(1, "Demo 10"),
              field(2, "Zelg"),
              field(3, "Demo 2"),
              field(4, "Äcker"),
              field(5, "ahorn"),
              field(6, "Hill", 1),
            ],
          }
        : { body: { account: testAccount } },
    );

    renderAt("/fields", <App />);

    const table = await screen.findByRole("table");
    // Each row by its field name; the rows that head a group by their text.
    expect(
      within(table)
        .getAllByRole("row")
        .slice(1)
        .map(
          (row) =>
            within(row).queryByRole("link")?.textContent ?? row.textContent,
        ),
    ).toEqual([
      "Conflicts first",
      "Hill",
      "All other fields",
      "Äcker",
      "ahorn",
      "Demo 2",
      "Demo 10",
      "Zelg",
    ]);
    // Each group is a row group headed by its name (NFR-09).
    expect(table.querySelectorAll("tbody")).toHaveLength(2);
    expect(screen.getByText("Conflicts first").closest("th")).toHaveAttribute(
      "scope",
      "rowgroup",
    );
  });

  it("filters the list by status, also from the address, and searches by name (UI-04)", async () => {
    const field = (index: number, name: string, extra: object) => ({
      ...northCopy,
      id: `0195a1b2-0000-7000-8000-0000000000b${index}`,
      name,
      possibleDuplicates: [],
      ...extra,
    });
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? {
            body: [
              field(1, "Hill", { openConflicts: 1 }),
              field(2, "Brook", { openEntries: 1 }),
              field(3, "Meadow", {}),
            ],
          }
        : { body: { account: testAccount } },
    );

    renderAt("/fields?filter=conflicts", <App />);

    const names = async () =>
      within(await screen.findByRole("table"))
        .getAllByRole("link")
        .map((link) => link.textContent);
    expect(await names()).toEqual(["Hill"]);
    expect(screen.getByRole("radio", { name: "Conflicts 1" })).toBeChecked();

    await userEvent.click(screen.getByRole("radio", { name: "To review 1" }));
    expect(await names()).toEqual(["Brook"]);

    await userEvent.click(screen.getByRole("radio", { name: "All 3" }));
    await userEvent.type(
      screen.getByRole("textbox", { name: "Search fields" }),
      "MEA",
    );
    expect(await names()).toEqual(["Meadow"]);

    await userEvent.type(
      screen.getByRole("textbox", { name: "Search fields" }),
      "x",
    );
    expect(screen.getByText("No fields match.")).toBeInTheDocument();
  });

  it("shows areas in the user's unit system (LANG-03)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? { body: [north] }
        : { body: { account: { ...testAccount, unitSystem: "Imperial" } } },
    );

    renderAt("/fields", <App />);

    // In the summary below the title and in the list.
    expect(await screen.findAllByText(/3\.09 ac/)).toHaveLength(2);
  });

  it("shows the key figures below the map and leads back to the list (UI-05)", async () => {
    fakeServer((request) => {
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: { ...detail, openConflicts: 0 } };
      }
      return { body: { account: testAccount } };
    });

    renderAt(`/fields/${north.id}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "All fields" })).toHaveAttribute(
      "href",
      "/fields",
    );
    expect(screen.getByText("Area").nextSibling).toHaveTextContent("1.25 ha");
    expect(screen.getByText("Guidance lines").nextSibling).toHaveTextContent(
      "1",
    );
    // Versions of all uploads together.
    expect(screen.getByText("Versions").nextSibling).toHaveTextContent("2");
    expect(screen.getByText("Created").nextSibling).toHaveTextContent(
      "Nov 17, 2026",
    );
    // The history: each upload's device above its versions, newest first.
    const history = screen.getByRole("region", { name: "History" });
    expect(
      within(history)
        .getAllByRole("listitem")
        .filter((item) => item.querySelector("ol") === null)
        .map((item) => within(item).getByText(/^Version \d$/).textContent),
    ).toEqual(["Version 2", "Version 1"]);
  });

  it("shows the history by upload and compares a version with the current one (UI-05)", async () => {
    const requests = fakeServer((request) => {
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: detail };
      }
      if (request.path === `/app/api/fields/${north.id}/versions/v1`) {
        return {
          body: {
            id: "v1",
            number: 1,
            createdAt: "2026-11-17T08:00:00+00:00",
            deviceName: null,
            isCurrent: false,
            state: { ...state, guidanceLines: [] },
            differencesToCurrent: [
              { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });

    renderAt(`/fields/${north.id}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Fendt 724")).toBeInTheDocument();
    expect(screen.getByText("Unknown device")).toBeInTheDocument();
    expect(screen.getByText("Guidance line “AB 1” added")).toBeInTheDocument();
    // The current version cannot be compared with itself.
    expect(
      screen.getAllByRole("button", {
        name: "Compare with the current version",
      }),
    ).toHaveLength(1);

    await userEvent.click(
      screen.getByRole("button", { name: "Compare with the current version" }),
    );

    // The comparison takes the keyboard focus (NFR-09).
    const heading = await screen.findByRole("heading", {
      name: "Version 1 compared with the current version",
    });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(screen.getByText("In the current version:")).toBeInTheDocument();
    expect(requests.some((r) => r.path.endsWith("/versions/v1"))).toBe(true);
    await userEvent.click(
      screen.getByRole("button", { name: "End comparison" }),
    );
    // The focus returns to the button that opened it.
    await waitFor(() =>
      expect(
        screen.getByRole("button", {
          name: "Compare with the current version",
        }),
      ).toHaveFocus(),
    );
    expect(
      screen.getByRole("region", { name: "Map of North" }),
    ).toBeInTheDocument();
  });
  it("restores a version after explaining what happens to devices (VER-06, UI-08)", async () => {
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path.endsWith("/restore")) {
        return { body: { versionId: "v3", number: 3 } };
      }
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: detail };
      }
      if (request.path === `/app/api/fields/${north.id}/versions/v1`) {
        return {
          body: {
            id: "v1",
            number: 1,
            createdAt: "2026-11-17T08:00:00+00:00",
            deviceName: null,
            isCurrent: false,
            state: { ...state, guidanceLines: [] },
            differencesToCurrent: [
              { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/fields/${north.id}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Compare with the current version",
      }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Restore this version" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "Version 1 becomes the current version again. Nothing is deleted.",
    );
    expect(dialog).toHaveTextContent(
      "Download the field again on every device",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Restore this version" }),
    );

    expect(
      await screen.findByText(
        "Version 1 restored as version 3. Devices receive it with their next download.",
      ),
    ).toBeInTheDocument();
    expect(
      requests.some(
        (r) =>
          r.method === "POST" &&
          r.path === `/app/api/fields/${north.id}/versions/v1/restore`,
      ),
    ).toBe(true);
    // The comparison is closed; the field's map is shown again.
    expect(
      screen.queryByRole("heading", {
        name: "Version 1 compared with the current version",
      }),
    ).not.toBeInTheDocument();
  });
  it("keeps the restore dialog open and busy until the server has answered, so it cannot be confirmed twice", async () => {
    let answer: (response: { body: unknown }) => void = () => {};
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path.endsWith("/restore")) {
        return new Promise((resolve) => {
          answer = resolve;
        });
      }
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: detail };
      }
      if (request.path === `/app/api/fields/${north.id}/versions/v1`) {
        return {
          body: {
            id: "v1",
            number: 1,
            createdAt: "2026-11-17T08:00:00+00:00",
            deviceName: null,
            isCurrent: false,
            state: { ...state, guidanceLines: [] },
            differencesToCurrent: [
              { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/fields/${north.id}`, <App />);
    await userEvent.click(
      await screen.findByRole("button", {
        name: "Compare with the current version",
      }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Restore this version" }),
    );
    const dialog = await screen.findByRole("dialog");
    const confirm = within(dialog).getByRole("button", {
      name: "Restore this version",
    });

    await userEvent.click(confirm);
    await userEvent.click(confirm);

    // While the server works, the dialog stays open and its action is busy.
    expect(screen.getByRole("dialog")).toBeInTheDocument();
    await waitFor(() => expect(confirm).toBeDisabled());
    answer({ body: { versionId: "v3", number: 3 } });

    await waitFor(() =>
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument(),
    );
    expect(requests.filter((r) => r.path.endsWith("/restore"))).toHaveLength(1);
  });
});
