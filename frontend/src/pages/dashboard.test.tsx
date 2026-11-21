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

const dashboard = {
  fieldCount: 3,
  conflicts: [
    {
      conflictId: "c1",
      fieldId: north,
      fieldName: "North",
      createdAt: hourAgo,
    },
    {
      conflictId: "c2",
      fieldId: south,
      fieldName: "South",
      createdAt: hourAgo,
    },
    {
      conflictId: "c3",
      fieldId: south,
      fieldName: "South",
      createdAt: hourAgo,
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
  { id: north, name: "North", area: 12_000, boundary: square },
  { id: south, name: "South", area: 8_000, boundary: square },
  { id: east, name: "East", area: 5_000, boundary: null },
].map((field) => ({
  ...field,
  lastChangedAt: hourAgo,
  openConflicts: 0,
  possibleDuplicates: [],
}));

function server(body: unknown) {
  return fakeServer(
    (request) => {
      if (request.path === "/app/api/dashboard") {
        return { body };
      }
      if (request.path === "/app/api/fields") {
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
      "/devices/new",
    );
    expect(
      screen.getByRole("heading", { name: "Moving from AgShare" }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/field dialog → “AgShare Upload”/),
    ).toBeInTheDocument();
  });

  it("says below the title what is waiting (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    expect(
      await screen.findByText(
        "3 conflicts, 3 uploads to check, and 1 possible duplicate are waiting for you.",
      ),
    ).toBeInTheDocument();
  });

  it("shows the fields on a map, marking those in conflict and those to review (UI-02)", async () => {
    server({
      ...dashboard,
      conflicts: [dashboard.conflicts[0]],
      // North has both a conflict and an entry.
      openEntries: [
        ...dashboard.openEntries,
        { fieldId: north, fieldName: "North", notices: 1, attentionEntries: 0 },
      ],
    });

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

  it("leads from the status to several conflicts in the field list, and straight to a single one", async () => {
    server(dashboard);
    const { unmount } = renderAt("/", <App />);
    expect(
      await screen.findByRole("link", { name: "Resolve the conflicts" }),
    ).toHaveAttribute("href", "/fields?filter=conflicts");
    expect(screen.getByText("Needs a decision")).toBeInTheDocument();
    unmount();

    server({ ...dashboard, conflicts: [dashboard.conflicts[0]] });
    renderAt("/", <App />);
    expect(
      await screen.findByRole("link", { name: "Resolve the conflict" }),
    ).toHaveAttribute("href", `/fields/${north}/conflicts/c1`);
  });

  it("leads from the status to the fields to review when there is no conflict", async () => {
    server({ ...dashboard, conflicts: [] });

    renderAt("/", <App />);

    expect(
      await screen.findByRole("link", { name: "Show the fields to review" }),
    ).toHaveAttribute("href", "/fields?filter=review");
  });

  it("follows new fields on the map while it stays open (UI-02)", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      let current = fields;
      fakeServer(
        (request) => {
          if (request.path === "/app/api/dashboard") {
            return { body: dashboard };
          }
          if (request.path === "/app/api/fields") {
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
        expect(await shown()).toEqual(["North: conflict", "South: conflict"]),
      );

      // A device uploads a new field; the page stays open.
      current = [
        ...fields,
        {
          ...fields[0],
          id: "0195a1b2-0000-7000-8000-0000000000f4",
          name: "West",
        },
      ];
      await vi.advanceTimersByTimeAsync(15_000);

      await waitFor(async () => expect(await shown()).toContain("West: field"));
    } finally {
      vi.useRealTimers();
    }
  });

  it("leads from the number to review to the list of things to do on the page (UI-02)", async () => {
    const scrolled: Element[] = [];
    Element.prototype.scrollIntoView = function (this: Element) {
      scrolled.push(this);
    };
    try {
      server(dashboard);
      renderAt("/", <App />);

      await userEvent.click(
        await screen.findByRole("link", { name: /^To review 3/ }),
      );

      const attention = screen.getByRole("region", {
        name: "Needs your attention",
      });
      expect(scrolled).toEqual([attention]);
      expect(attention).toHaveFocus();
    } finally {
      // @ts-expect-error jsdom has no scrollIntoView of its own.
      delete Element.prototype.scrollIntoView;
    }
  });

  it("asks to review possible duplicates when nothing else is waiting (UI-02)", async () => {
    server({ ...dashboard, conflicts: [], openEntries: [] });

    renderAt("/", <App />);

    expect(
      await screen.findByText("1 possible duplicate is waiting for you."),
    ).toBeInTheDocument();
    expect(screen.queryByText("All clear")).not.toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Show the possible duplicates" }),
    ).toHaveAttribute("href", "/fields?filter=duplicates");
  });

  it("uses the singular for a single thing that is waiting", async () => {
    server({
      ...dashboard,
      conflicts: [dashboard.conflicts[0]],
      openEntries: [],
      possibleDuplicates: [],
    });

    renderAt("/", <App />);

    expect(
      await screen.findByText("1 conflict is waiting for you."),
    ).toBeInTheDocument();
  });

  it("shows the numbers, each leading to where it is handled (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const conflicts = await screen.findByRole("link", {
      name: "Open conflicts 3 in 2 fields",
    });
    expect(conflicts).toHaveAttribute("href", "/fields?filter=conflicts");
    // Only numbers that need attention are coloured.
    expect(within(conflicts).getByText("3")).toHaveAttribute(
      "data-tone",
      "alert",
    );
    expect(
      screen.getByRole("link", {
        name: "To review 3 2 notices, 1 upload not applied",
      }),
    ).toHaveAttribute("href", "/#attention");
    // The total area comes from the field list.
    expect(
      await screen.findByRole("link", { name: "Fields 3 2.5 ha in total" }),
    ).toHaveAttribute("href", "/fields");
    expect(
      screen.getByRole("link", { name: "Devices 1 Last seen 1 hour ago" }),
    ).toHaveAttribute("href", "/devices");
  });

  it("lists conflicts first, then entries, then possible duplicates, each with its action (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const attention = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    expect(
      within(attention)
        .getAllByRole("heading", { level: 3 })
        .map((heading) => heading.textContent),
    ).toEqual(["Conflicts", "To review", "Possible duplicates"]);
    // One conflict leads to its resolution, several to the field.
    expect(
      within(attention).getByRole("link", {
        name: "Resolve the conflict in North",
      }),
    ).toHaveAttribute("href", `/fields/${north}/conflicts/c1`);
    expect(
      within(attention).getByRole("link", {
        name: "Resolve the 2 conflicts in South",
      }),
    ).toHaveAttribute("href", `/fields/${south}`);
    expect(attention).toHaveTextContent(
      "2 conflicts: devices changed the same parts.",
    );
    expect(
      within(attention).getByRole("link", { name: "Review South" }),
    ).toHaveAttribute("href", `/fields/${south}`);
    expect(attention).toHaveTextContent("2 notices, 1 upload not applied");
    expect(attention).toHaveTextContent("East and North may be the same field");
  });

  it("shows the first entries and the others on request", async () => {
    const entries = ["A", "B", "C", "D", "E", "F"].map((name, index) => ({
      fieldId: `0195a1b2-0000-7000-8000-00000000010${index}`,
      fieldName: name,
      notices: 1,
      attentionEntries: 0,
    }));
    server({ ...dashboard, openEntries: entries });

    renderAt("/", <App />);

    const attention = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    expect(
      within(attention).queryByRole("link", { name: "Review E" }),
    ).not.toBeInTheDocument();
    await userEvent.click(
      within(attention).getByRole("button", { name: "Show 2 more" }),
    );
    expect(
      within(attention).getByRole("link", { name: "Review F" }),
    ).toBeInTheDocument();
    expect(
      within(attention).getByRole("button", { name: "Show fewer" }),
    ).toHaveAttribute("aria-expanded", "true");
  });

  it("shows the devices and recent activity by day (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const devices = await screen.findByRole("region", { name: "Devices" });
    expect(devices).toHaveTextContent("Fendt 724Last seen 1 hour ago");
    const activity = screen.getByRole("region", { name: "Recent activity" });
    expect(
      within(activity)
        .getAllByRole("heading", { level: 3 })
        .map((heading) => heading.textContent),
    ).toEqual([
      formatDay(new Date(hourAgo), "en"),
      formatDay(new Date(threeDaysAgo), "en"),
    ]);
    expect(activity).toHaveTextContent("Fendt 724 uploaded North (version 3)");
    expect(activity).toHaveTextContent("You moved East to the trash");
    expect(
      within(activity).getByRole("link", { name: "East" }),
    ).toHaveAttribute("href", `/fields/${east}`);
  });

  it("says when everything is up to date", async () => {
    server({
      ...emptyDashboard,
      fieldCount: 1,
      devices: dashboard.devices,
    });

    renderAt("/", <App />);

    expect(
      await screen.findByText("Everything is up to date."),
    ).toBeInTheDocument();
    expect(
      screen.getByText("Nothing needs your attention."),
    ).toBeInTheDocument();
    expect(screen.getByText("All clear")).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Open the fields" }),
    ).toHaveAttribute("href", "/fields");
    const conflicts = screen.getByRole("link", {
      name: "Open conflicts 0 None open",
    });
    expect(within(conflicts).getByText("0")).toHaveAttribute(
      "data-tone",
      "neutral",
    );
    // The number still leads to the panel, which says that nothing is waiting.
    Element.prototype.scrollIntoView = () => undefined;
    try {
      await userEvent.click(screen.getByRole("link", { name: /^To review 0/ }));
      expect(
        screen.getByRole("region", { name: "Needs your attention" }),
      ).toHaveFocus();
    } finally {
      // @ts-expect-error jsdom has no scrollIntoView of its own.
      delete Element.prototype.scrollIntoView;
    }
  });

  it("keeps the guide while there are no fields, also after the first device was added (UI-08)", async () => {
    server({ ...emptyDashboard, devices: dashboard.devices });

    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", { name: "Moving from AgShare" }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/field dialog → “AgShare Upload”/),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Fendt 724" })).toBeInTheDocument();
  });

  it("marks a pair as not the same field (VER-07)", async () => {
    const requests = server(dashboard);
    renderAt("/", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Not the same field" }),
    );

    await waitFor(() =>
      expect(
        requests.some(
          (r) =>
            r.method === "POST" &&
            r.path === `/app/api/fields/${east}/duplicates/${north}/dismiss`,
        ),
      ).toBe(true),
    );
  });

  it("leaves the AgShare guide to the devices page once there are fields (UI-08)", async () => {
    server(dashboard);
    renderAt("/", <App />);

    await screen.findByRole("region", { name: "Recent activity" });
    expect(screen.queryByText("Moving from AgShare")).not.toBeInTheDocument();
  });
});
