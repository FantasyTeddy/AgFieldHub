import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const north = "0195a1b2-0000-7000-8000-0000000000f1";
const south = "0195a1b2-0000-7000-8000-0000000000f2";
const east = "0195a1b2-0000-7000-8000-0000000000f3";

const hourAgo = new Date(Date.now() - 3_600_000).toISOString();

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
      time: hourAgo,
      kind: "Deletion",
      fieldId: east,
      fieldName: "East",
      deviceId: null,
      deviceName: null,
      versionNumber: null,
    },
  ],
};

function server(body: unknown) {
  return fakeServer(
    (request) =>
      request.path === "/app/api/dashboard"
        ? { body }
        : { body: { account: testAccount } },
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

  it("lists what needs attention, each leading to where it is handled (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    const attention = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    // One conflict leads to its resolution, several to the field.
    expect(
      within(attention).getByText(
        /Conflict in .*: choose which variant to keep/,
      ),
    ).toBeInTheDocument();
    const links = within(attention).getAllByRole("link");
    expect(
      links.map((link) => [link.textContent, link.getAttribute("href")]),
    ).toEqual([
      ["North", `/fields/${north}/conflicts/c1`],
      ["South", `/fields/${south}`],
      ["South", `/fields/${south}`],
      ["East", `/fields/${east}`],
      ["North", `/fields/${north}`],
    ]);
    expect(attention).toHaveTextContent("2 conflicts in South");
    expect(attention).toHaveTextContent(
      "South: 2 notices, 1 upload not applied",
    );
    expect(attention).toHaveTextContent("East and North may be the same field");
    // The dashboard lists the conflicts itself, so there is no banner (the user's choice).
    expect(
      screen.queryByRole("region", { name: /Conflicts in/ }),
    ).not.toBeInTheDocument();
  });

  it("shows the fields, the devices and recent activity (UI-02)", async () => {
    server(dashboard);

    renderAt("/", <App />);

    expect(await screen.findByText("3 fields")).toBeInTheDocument();
    const devices = screen.getByRole("region", { name: "Devices" });
    expect(devices).toHaveTextContent("Fendt 724 · Last seen 1 hour ago");
    const activity = screen.getByRole("region", { name: "Recent activity" });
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

  it("names conflict links by what they do, and does not poll the banner (NFR-09, UI-03)", async () => {
    const requests = server(dashboard);
    renderAt("/", <App />);

    expect(
      await screen.findByRole("link", {
        name: "Resolve the conflict in North",
      }),
    ).toHaveAttribute("href", `/fields/${north}/conflicts/c1`);
    expect(
      screen.getByRole("link", { name: "Open South, which has 2 conflicts" }),
    ).toHaveAttribute("href", `/fields/${south}`);
    expect(requests.some((r) => r.path === "/app/api/conflicts")).toBe(false);
  });

  it("keeps the AgShare guide reachable later (UI-08)", async () => {
    server(dashboard);
    renderAt("/", <App />);

    expect(
      await screen.findByText("Moving from AgShare", { selector: "summary *" }),
    ).toBeInTheDocument();
  });
});
