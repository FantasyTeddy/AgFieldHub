import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../App.tsx";
import { formatDay } from "../i18n/format.ts";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

// The map itself is Leaflet; the test sees which fields it is given and how each is marked.
vi.mock("../components/FieldMap.tsx", () => ({
  FieldMap: ({
    label,
    fields,
  }: {
    label: string;
    fields: { name: string; marker?: string }[];
  }) => (
    <ul aria-label={label}>
      {fields.map((field) => (
        <li key={field.name}>{`${field.name}: ${field.marker ?? "field"}`}</li>
      ))}
    </ul>
  ),
}));

const north = "0195a1b2-0000-7000-8000-0000000000f1";
const south = "0195a1b2-0000-7000-8000-0000000000f2";
const east = "0195a1b2-0000-7000-8000-0000000000f3";

const hourAgo = new Date(Date.now() - 3_600_000).toISOString();
const threeDaysAgo = new Date(Date.now() - 3 * 24 * 3_600_000).toISOString();

const conflictDetails = {
  upload: { deviceId: "d2", deviceName: "John Deere 6R" },
  other: { deviceId: "d1", deviceName: "Fendt 724" },
  parts: [
    { part: "Boundary", lineName: null },
    { part: "GuidanceLine", lineName: "AB 1" },
  ],
};

const dashboard = {
  fieldCount: 3,
  conflicts: [
    {
      conflictId: "c1",
      fieldId: north,
      fieldName: "North",
      createdAt: hourAgo,
      ...conflictDetails,
    },
    {
      conflictId: "c2",
      fieldId: south,
      fieldName: "South",
      createdAt: hourAgo,
      ...conflictDetails,
    },
    {
      conflictId: "c3",
      fieldId: south,
      fieldName: "South",
      createdAt: hourAgo,
      ...conflictDetails,
    },
  ],
  possibleDuplicates: [
    { fieldId: east, name: "East", otherFieldId: north, otherName: "North" },
  ],
  openEntries: [
    { fieldId: south, fieldName: "South", notices: 2, attentionEntries: 1 },
  ],
  devices: [{ id: "d1", name: "Fendt 724", lastSeenAt: hourAgo }],
  activity: [
    {
      time: hourAgo,
      kind: "Upload",
      fieldId: north,
      fieldName: "North",
      deviceId: "d1",
      deviceName: "Fendt 724",
      versionNumber: 3,
    },
    {
      time: threeDaysAgo,
      kind: "Deletion",
      fieldId: east,
      fieldName: "East",
      deviceId: null,
      deviceName: null,
      versionNumber: null,
    },
  ],
};

const square = {
  outer: [
    { lat: 47, lon: 8 },
    { lat: 47, lon: 8.001 },
    { lat: 47.001, lon: 8.001 },
    { lat: 47.001, lon: 8 },
  ],
  holes: [],
};

/** The field list, which has the areas and boundaries the dashboard shows. */
const fields = [
  // North has both a conflict and an entry.
  {
    id: north,
    name: "North",
    area: 12_000,
    boundary: square,
    openConflicts: 1,
    openEntries: 1,
  },
  {
    id: south,
    name: "South",
    area: 8_000,
    boundary: square,
    openConflicts: 0,
    openEntries: 3,
  },
  {
    id: east,
    name: "East",
    area: 5_000,
    boundary: null,
    openConflicts: 0,
    openEntries: 0,
  },
].map((field) => ({
  ...field,
  lastChangedAt: hourAgo,
  possibleDuplicates: [],
}));

function server(body: unknown) {
  return fakeServer(
    (request) => {
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: fields };
      }
      return { body: { account: testAccount } };
    },
    { conflicts: dashboard.conflicts },
  );
}

describe("dashboard", () => {
  it("shows a new account how to connect a device and move from AgShare (UI-02, UI-08)", async () => {
    server(emptyDashboard);

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", {
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Add device" })).toHaveAttribute(
      "href",
      "/farms/farm-1/devices/new",
    );
    expect(
      screen.getByRole("heading", { name: "Moving from AgShare" }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/Field dialog → “AgShare Upload”/),
    ).toBeInTheDocument();
  });

  it("says in the heading what is waiting, below it the fields and their area (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "3 conflicts, 2 to check",
      }),
    ).toBeInTheDocument();
    // The total area comes from the field list.
    expect(
      await screen.findByRole("link", { name: "3 fields, 2.50 ha" }),
    ).toHaveAttribute("href", "/farms/farm-1/fields");
    // The tab keeps the name of the page.
    expect(document.title).toMatch(/^Overview/);
  });

  it("shows the fields on a map, marking those in conflict and those to check (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const map = await screen.findByRole("list", { name: "Map of all fields" });
    // East has no boundary and is left out; a conflict counts more than entries to review.
    await waitFor(() =>
      expect(
        within(map)
          .getAllByRole("listitem")
          .map((item) => item.textContent),
      ).toEqual(["North: conflict", "South: review"]),
    );
  });

  it("follows new fields on the map while it stays open (UI-02)", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      let current = fields;
      fakeServer(
        (request) => {
          if (request.path === "/app/api/farms/farm-1/dashboard") {
            return { body: dashboard };
          }
          if (request.path === "/app/api/farms/farm-1/fields") {
            return { body: current };
          }
          return { body: { account: testAccount } };
        },
        { conflicts: dashboard.conflicts },
      );
      renderAt("/", <App />);
      const shown = async () =>
        within(await screen.findByRole("list", { name: "Map of all fields" }))
          .getAllByRole("listitem")
          .map((item) => item.textContent);
      await waitFor(async () =>
        expect(await shown()).toEqual(["North: conflict", "South: review"]),
      );

      // A device uploads a new field; the page stays open.
      current = [
        ...fields,
        {
          ...fields[0],
          id: "0195a1b2-0000-7000-8000-0000000000f4",
          name: "West",
          openConflicts: 0,
          openEntries: 0,
        },
      ];
      await vi.advanceTimersByTimeAsync(15_000);

      await waitFor(async () => expect(await shown()).toContain("West: field"));
    } finally {
      vi.useRealTimers();
    }
  });

  it("asks to check possible duplicates when nothing else is waiting (UI-02)", async () => {
    server({ ...dashboard, conflicts: [], openEntries: [] });

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "1 to check",
      }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Check East and North" }),
    ).toHaveAttribute("href", `/farms/farm-1/fields/${east}`);
    // Neither is the main one: each name leads to its field.
    const tasks = screen.getByRole("region", { name: "Needs your attention" });
    expect(within(tasks).getByRole("link", { name: "East" })).toHaveAttribute(
      "href",
      `/farms/farm-1/fields/${east}`,
    );
    expect(within(tasks).getByRole("link", { name: "North" })).toHaveAttribute(
      "href",
      `/farms/farm-1/fields/${north}`,
    );
  });

  it("counts what is listed: a conflict, and each thing to check", async () => {
    server({
      ...dashboard,
      conflicts: [dashboard.conflicts[0]],
      // South has an entry and is a possible duplicate too.
      possibleDuplicates: [
        {
          fieldId: south,
          name: "South",
          otherFieldId: north,
          otherName: "North",
        },
      ],
    });

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "1 conflict, 2 to check",
      }),
    ).toBeInTheDocument();
  });

  it("says in a sentence of its own when one side of a conflict is the web interface", async () => {
    server({
      ...dashboard,
      conflicts: [
        {
          ...dashboard.conflicts[0],
          other: { deviceId: null, deviceName: null },
        },
      ],
    });

    renderAt("/", <App />);

    expect(
      await screen.findByText(
        "Changed in the web interface and by John Deere 6R: boundary and guidance line “AB 1”.",
      ),
    ).toBeInTheDocument();
  });

  it("lists conflicts first, then entries, then possible duplicates, each with its action (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const attention = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    expect(
      within(attention)
        .getAllByRole("listitem")
        .map((item) => item.textContent),
    ).toEqual([
      "NorthResolveFendt 724 and John Deere 6R both changed: boundary and guidance line “AB 1”.",
      "SouthResolve2 open conflicts",
      "SouthCheck2 uploads to check. An upload was not applied.",
      "East and NorthCheckThey may be the same field.",
    ]);
    // One conflict leads to its choices, several to the field.
    expect(
      within(attention).getByRole("link", {
        name: "Resolve the conflict in North",
      }),
    ).toHaveAttribute("href", `/farms/farm-1/fields/${north}/conflicts/c1`);
    expect(
      within(attention).getByRole("link", {
        name: "Resolve the conflict in South",
      }),
    ).toHaveAttribute("href", `/farms/farm-1/fields/${south}`);
    expect(
      within(attention).getByRole("link", { name: "Check South" }),
    ).toHaveAttribute("href", `/farms/farm-1/fields/${south}`);
    expect(
      within(attention).getByRole("link", { name: "Check East and North" }),
    ).toHaveAttribute("href", `/farms/farm-1/fields/${east}`);
  });

  it("shows the first entries and the others on request", async () => {
    const entries = ["A", "B", "C", "D", "E", "F"].map((name, index) => ({
      fieldId: `0195a1b2-0000-7000-8000-00000000010${index}`,
      fieldName: name,
      notices: 1,
      attentionEntries: 0,
    }));
    server({ ...dashboard, openEntries: entries, possibleDuplicates: [] });

    renderAt("/", <App />);

    const attention = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    expect(
      within(attention).queryByRole("link", { name: "Check E" }),
    ).not.toBeInTheDocument();
    await userEvent.click(
      within(attention).getByRole("button", { name: "Show 2 more" }),
    );
    expect(
      within(attention).getByRole("link", { name: "Check F" }),
    ).toBeInTheDocument();
    expect(
      within(attention).getByRole("button", { name: "Show fewer" }),
    ).toHaveAttribute("aria-expanded", "true");
  });

  it("shows the devices and recent activity by day (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const devices = await screen.findByRole("region", { name: "Devices" });
    expect(devices).toHaveTextContent("Fendt 7241 hour ago");
    expect(
      within(devices).getByRole("link", { name: "Fendt 724" }),
    ).toHaveAttribute("href", "/farms/farm-1/devices/d1");
    // One section, with the days as headings in it.
    const activity = screen.getByRole("region", { name: "Activity" });
    const day = (time: string) =>
      within(activity).getByRole("heading", {
        level: 3,
        name: formatDay(new Date(time), "en"),
      }).parentElement!;
    const north3 = within(day(hourAgo)).getByRole("listitem");
    expect(north3).toHaveTextContent("Uploaded by Fendt 724, version 3");
    expect(within(north3).getByRole("link", { name: "North" })).toHaveAttribute(
      "href",
      `/farms/farm-1/fields/${north}`,
    );
    const older = day(threeDaysAgo);
    expect(older).toHaveTextContent("You moved it to the trash");
    expect(older).not.toHaveTextContent("North");
    expect(within(older).getByRole("link", { name: "East" })).toHaveAttribute(
      "href",
      `/farms/farm-1/fields/${east}`,
    );
  });

  it("marks a conflict in the activity only while it is open", async () => {
    const entry = (time: string, fieldId: string, fieldName: string) => ({
      ...dashboard.activity[0],
      kind: "Conflict",
      time,
      fieldId,
      fieldName,
    });
    server({
      ...dashboard,
      activity: [
        entry(hourAgo, north, "North"),
        // An earlier one of the same field, resolved since.
        entry(threeDaysAgo, north, "North"),
        entry(threeDaysAgo, east, "East"),
      ],
    });

    renderAt("/", <App />);

    const activity = await screen.findByRole("region", { name: "Activity" });
    expect(
      within(activity)
        .getAllByRole("listitem")
        .map((item) => item.querySelector("[data-open]") !== null),
    ).toEqual([true, false, false]);
  });

  it("says when nothing needs attention", async () => {
    server({
      ...emptyDashboard,
      fieldCount: 1,
      devices: dashboard.devices,
    });

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Nothing needs your attention",
      }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("region", { name: "Needs your attention" }),
    ).not.toBeInTheDocument();
  });

  it("keeps the guide while there are no fields, also after the first device was added (UI-08)", async () => {
    server({ ...emptyDashboard, devices: dashboard.devices });

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", { name: "Moving from AgShare" }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/Field dialog → “AgShare Upload”/),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Fendt 724" })).toBeInTheDocument();
  });

  it("leaves the AgShare guide to the devices page once there are fields (UI-08)", async () => {
    server(dashboard);
    renderAt("/", <App />);

    await screen.findByRole("region", { name: "Devices" });
    expect(screen.queryByText("Moving from AgShare")).not.toBeInTheDocument();
  });
});
