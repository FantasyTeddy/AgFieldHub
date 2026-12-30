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
    state: shown,
    others = [],
  }: {
    label: string;
    fields?: { name: string; marker?: string }[];
    state?: { guidanceLines: { name: string }[] };
    others?: { name: string; guidanceLines: { name: string }[] }[];
  }) => (
    <section aria-label={label}>
      <p>{`solid: ${shown?.guidanceLines.map((line) => line.name).join() ?? ""}`}</p>
      {others.map((other) => (
        <p
          key={other.name}
        >{`dashed: ${other.name} ${other.guidanceLines.map((line) => line.name).join()}`}</p>
      ))}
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
      request.path === "/app/api/farms/farm-1/fields"
        ? { body: [north, { ...northCopy, openEntries: 2 }] }
        : { body: { account: testAccount } },
    );

    renderAt("/farms/farm-1/fields", <App />);

    const list = await screen.findByRole("list", { name: "Fields" });
    const rows = within(list).getAllByRole("listitem");
    expect(rows[0]).toHaveTextContent("North");
    expect(rows[0]).toHaveTextContent("1.25 ha");
    expect(rows[0]).toHaveTextContent("Conflict");
    expect(rows[0]).toHaveTextContent("Possible duplicate");
    expect(rows[1]).not.toHaveTextContent("Conflict");
    expect(rows[1]).toHaveTextContent("To check");
    expect(
      screen.getByRole("heading", { level: 1, name: "2 fields, 2.50 ha" }),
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
      request.path === "/app/api/farms/farm-1/fields"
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
    renderAt("/farms/farm-1/fields", <App />);

    const map = await screen.findByRole("region", {
      name: "Map of all fields",
    });
    expect(
      within(map)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      "Hill: conflict",
      "Brook: review",
      "Copy: duplicate",
      "Meadow: field",
    ]);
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
      request.path === "/app/api/farms/farm-1/fields"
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

    renderAt("/farms/farm-1/fields", <App />);

    const list = await screen.findByRole("list", { name: "Fields" });
    expect(
      within(list)
        .getAllByRole("link")
        .map((link) => link.textContent),
    ).toEqual(["Hill", "Äcker", "ahorn", "Demo 2", "Demo 10", "Zelg"]);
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
      request.path === "/app/api/farms/farm-1/fields"
        ? {
            body: [
              field(1, "Hill", { openConflicts: 1 }),
              field(2, "Brook", { openEntries: 1 }),
              field(3, "Meadow", {}),
            ],
          }
        : { body: { account: testAccount } },
    );

    renderAt("/farms/farm-1/fields?filter=conflicts", <App />);

    const names = async () =>
      within(await screen.findByRole("list", { name: "Fields" }))
        .getAllByRole("link")
        .map((link) => link.textContent);
    expect(await names()).toEqual(["Hill"]);
    // The button says what the list is narrowed to.
    await userEvent.click(
      screen.getByRole("button", { name: "Filter: Conflicts" }),
    );
    expect(
      await screen.findByRole("menuitemradio", { name: "Conflicts (1)" }),
    ).toBeChecked();
    await userEvent.click(
      screen.getByRole("menuitemradio", { name: "To check (1)" }),
    );
    expect(await names()).toEqual(["Brook"]);
    // The map shows the same fields as the list.
    const map = screen.getByRole("region", { name: "Map of all fields" });
    expect(
      within(map)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual(["Brook: review"]);

    await userEvent.click(
      screen.getByRole("button", { name: "Filter: To check" }),
    );
    await userEvent.click(
      await screen.findByRole("menuitemradio", { name: "All (3)" }),
    );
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
      request.path === "/app/api/farms/farm-1/fields"
        ? { body: [north] }
        : { body: { account: { ...testAccount, unitSystem: "Imperial" } } },
    );

    renderAt("/farms/farm-1/fields", <App />);

    // In the summary below the title and in the list.
    expect(await screen.findAllByText(/3\.09 ac/)).toHaveLength(2);
  });

  it("shows the key figures and the history and leads back to the list (UI-05)", async () => {
    fakeServer((request) => {
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}`) {
        return { body: { ...detail, openConflicts: 0 } };
      }
      return { body: { account: testAccount } };
    });

    renderAt(`/farms/farm-1/fields/${north.id}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "All fields" })).toHaveAttribute(
      "href",
      "/farms/farm-1/fields",
    );
    expect(screen.getByText("Area").nextSibling).toHaveTextContent("1.25 ha");
    expect(screen.getByText("Guidance lines").nextSibling).toHaveTextContent(
      "1",
    );
    // The history, newest first, with what changed, when and from where.
    const history = screen.getByRole("region", { name: "History" });
    expect(
      within(history)
        .getAllByRole("listitem")
        .filter((item) => item.querySelector("ol") === null)
        .map((item) => item.textContent),
    ).toEqual([
      expect.stringMatching(
        /^Guidance line “AB 1” added Version 2, Nov 17, 2026, .*, Fendt 724, in use now$/,
      ),
      expect.stringMatching(
        /^Field created Version 1, Nov 17, 2026, .*, Unknown device$/,
      ),
    ]);
  });

  it("says who made a version in the web interface (FRM-07)", async () => {
    const made = (number: number, kind: string, person: object, more = {}) => ({
      deviceId: null,
      deviceName: null,
      versions: [
        {
          id: `v${number}`,
          number,
          createdAt: "2026-11-17T09:00:00+00:00",
          deviceId: null,
          deviceName: null,
          person,
          kind,
          changes: [{ part: "Boundary", lineName: null, change: "Changed" }],
          ...more,
        },
      ],
    });
    const anna = { name: "Anna Miller", isYou: false };
    fakeServer((request) => {
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v4", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}`) {
        return {
          body: {
            ...detail,
            currentVersionId: "v4",
            history: [
              made(4, "Restore", anna, { restoredVersionNumber: 2 }),
              made(3, "Resolution", { name: null, isYou: false }),
              ...detail.history,
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/farms/farm-1/fields/${north.id}`, <App />);

    const history = await screen.findByRole("region", { name: "History" });
    expect(history).toHaveTextContent(
      "Version 2 restored by Anna Miller, boundary changed Version 4,",
    );
    expect(history).toHaveTextContent(
      "Conflict resolved by a deleted account, boundary changed",
    );
    expect(history).not.toHaveTextContent("Web interface");
  });

  it("shows the history by upload and compares a version with the current one (UI-05)", async () => {
    const requests = fakeServer((request) => {
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}`) {
        return { body: detail };
      }
      if (
        request.path === `/app/api/farms/farm-1/fields/${north.id}/versions/v1`
      ) {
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

    renderAt(`/farms/farm-1/fields/${north.id}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    // The map shows the field as it is. The current version cannot be compared with itself.
    const map = () => screen.getByRole("region", { name: "Map of North" });
    expect(await screen.findByText("solid: AB 1")).toBeInTheDocument();
    const history = screen.getByRole("region", { name: "History" });
    expect(within(history).getAllByRole("button")).toHaveLength(1);

    await userEvent.click(
      within(history).getByRole("button", { name: /Version 1/ }),
    );

    // The comparison takes the keyboard focus (NFR-09).
    const heading = await screen.findByRole("heading", {
      name: "Version 1 compared with the current version",
    });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(
      screen.getByText("Guidance line “AB 1” is missing"),
    ).toBeInTheDocument();
    expect(requests.some((r) => r.path.endsWith("/versions/v1"))).toBe(true);
    // The map shows version 1, dashed what only the current version has; the figures are those of version 1.
    expect(map()).toHaveTextContent("solid: dashed: North AB 1");
    expect(screen.getByText("Guidance lines").nextSibling).toHaveTextContent(
      "0",
    );

    await userEvent.click(
      screen.getByRole("button", { name: "Back to the current one" }),
    );
    // The focus returns to the button that opened it.
    await waitFor(() =>
      expect(
        within(history).getByRole("button", { name: /Version 1/ }),
      ).toHaveFocus(),
    );
    expect(map()).toHaveTextContent("solid: AB 1");
    expect(map()).not.toHaveTextContent("dashed");
  });

  it("shows a possible duplicate on the map and marks it as not the same field (VER-07)", async () => {
    let dismissed = false;
    const requests = fakeServer((request) => {
      if (request.method === "POST") {
        dismissed = true;
        return { status: 204 };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return {
          body: [
            { ...north, possibleDuplicates: dismissed ? [] : [northCopy.id] },
            northCopy,
          ],
        };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}`) {
        return { body: detail };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/farms/farm-1/fields/${north.id}`, <App />);

    expect(
      await screen.findByRole("link", { name: "North copy" }),
    ).toHaveAttribute("href", `/farms/farm-1/fields/${northCopy.id}`);
    // The mark is explained where it is shown (UI-08).
    expect(
      screen.getByText(/Fields are never merged automatically/),
    ).toBeInTheDocument();
    expect(await screen.findByText(/^dashed: North copy/)).toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Not the same field" }),
    );

    await waitFor(() =>
      expect(
        screen.queryByRole("link", { name: "North copy" }),
      ).not.toBeInTheDocument(),
    );
    expect(
      requests.some(
        (r) =>
          r.method === "POST" &&
          r.path ===
            `/app/api/farms/farm-1/fields/${north.id}/duplicates/${northCopy.id}/dismiss`,
      ),
    ).toBe(true);
  });

  it("restores a version after explaining what happens to devices (VER-06, UI-08)", async () => {
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path.endsWith("/restore")) {
        return { body: { versionId: "v3", number: 3 } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}`) {
        return { body: detail };
      }
      if (
        request.path === `/app/api/farms/farm-1/fields/${north.id}/versions/v1`
      ) {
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
    renderAt(`/farms/farm-1/fields/${north.id}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: /Version 1/,
      }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Restore version 1" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "Version 1 becomes the current version again. Nothing is deleted.",
    );
    expect(dialog).toHaveTextContent(
      "Download the field again on every device",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Restore version 1" }),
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
          r.path ===
            `/app/api/farms/farm-1/fields/${north.id}/versions/v1/restore`,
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
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${north.id}`) {
        return { body: detail };
      }
      if (
        request.path === `/app/api/farms/farm-1/fields/${north.id}/versions/v1`
      ) {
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
    renderAt(`/farms/farm-1/fields/${north.id}`, <App />);
    await userEvent.click(
      await screen.findByRole("button", {
        name: /Version 1/,
      }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Restore version 1" }),
    );
    const dialog = await screen.findByRole("dialog");
    const confirm = within(dialog).getByRole("button", {
      name: "Restore version 1",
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
