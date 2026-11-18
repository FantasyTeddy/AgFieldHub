import { act, screen, waitFor, within } from "@testing-library/react";
import { focusManager } from "@tanstack/react-query";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import {
  fakeServer,
  renderAt,
  testAccount,
  type ReceivedRequest,
} from "../../test/render.tsx";

// Leaflet needs a real layout; the end-to-end tests cover the map.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({ label }: { label: string }) => (
    <section aria-label={label}>map</section>
  ),
}));

const fieldId = "0195a1b2-0000-7000-8000-0000000000f1";
const otherFieldId = "0195a1b2-0000-7000-8000-0000000000f2";

const state = {
  name: "North",
  origin: { lat: 47, lon: 8 },
  boundary: null,
  guidanceLines: [],
};

const detail = {
  id: fieldId,
  state,
  area: 0,
  currentVersionId: "v3",
  createdAt: "2026-11-17T08:00:00+00:00",
  trashedAt: null as string | null,
  openConflicts: 1,
  history: [],
};

function conflict(
  parts: { part: string; lineName: string | null; inUse: string }[],
  currentVersionId = "v3",
) {
  return {
    id: "c1",
    createdAt: "2026-11-17T10:00:00+00:00",
    currentVersionId,
    upload: {
      versionId: "v3",
      number: 3,
      createdAt: "2026-11-17T10:00:00+00:00",
      deviceId: "d2",
      deviceName: "Second tractor",
      state,
    },
    other: {
      versionId: "v2",
      number: 2,
      createdAt: "2026-11-17T09:00:00+00:00",
      deviceId: "d1",
      deviceName: "Fendt 724",
      state,
    },
    parts,
  };
}

const twoParts = conflict([
  { part: "Boundary", lineName: null, inUse: "Upload" },
  { part: "GuidanceLine", lineName: "AB 1", inUse: "Upload" },
]);

/** A server with one field in conflict. The resolve request is answered by the given function. */
function serverWithConflict(
  /** The conflict, or a function that gives the conflict as the server has it at each request. */
  fieldConflict:
    ReturnType<typeof conflict> | (() => ReturnType<typeof conflict>),
  resolve: (request: ReceivedRequest) => { status?: number; body: unknown },
  field: typeof detail = detail,
) {
  return fakeServer(
    (request) => {
      if (request.method === "POST" && request.path.endsWith("/resolve")) {
        return resolve(request);
      }
      if (request.path === `/app/api/fields/${fieldId}/conflicts`) {
        return {
          body: [
            typeof fieldConflict === "function"
              ? fieldConflict()
              : fieldConflict,
          ],
        };
      }
      if (request.path === `/app/api/fields/${fieldId}/entries`) {
        return { body: { currentVersionId: "v3", entries: [] } };
      }
      if (request.path === `/app/api/fields/${fieldId}`) {
        return { body: field };
      }
      return { body: { account: testAccount } };
    },
    {
      conflicts: [
        {
          conflictId: "c1",
          fieldId,
          fieldName: "North",
          createdAt: "2026-11-17T10:00:00+00:00",
        },
      ],
    },
  );
}

describe("conflicts", () => {
  it("names the field in conflict and links to its resolution (UI-03)", async () => {
    fakeServer(() => ({ body: { account: testAccount } }), {
      conflicts: [
        { conflictId: "c1", fieldId, fieldName: "North", createdAt: "" },
      ],
    });

    renderAt("/settings", <App />);

    const banner = await screen.findByRole("region", {
      name: "Conflict in North",
    });
    expect(within(banner).getByRole("link", { name: "North" })).toHaveAttribute(
      "href",
      `/fields/${fieldId}/conflicts/c1`,
    );
    // Shown on every page, so not announced as an alert on each page load.
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("links a field with several conflicts to the field (UI-03)", async () => {
    fakeServer(() => ({ body: { account: testAccount } }), {
      conflicts: [
        { conflictId: "c1", fieldId, fieldName: "North", createdAt: "" },
        { conflictId: "c2", fieldId, fieldName: "North", createdAt: "" },
      ],
    });

    renderAt("/settings", <App />);

    const banner = await screen.findByRole("region", { name: /Conflict/ });
    expect(within(banner).getByRole("link", { name: "North" })).toHaveAttribute(
      "href",
      `/fields/${fieldId}`,
    );
  });

  it("names up to three fields and counts the others, which lead to the field list (UI-03)", async () => {
    const field = (index: number, name: string) => ({
      conflictId: `c${index}`,
      fieldId: `0195a1b2-0000-7000-8000-00000000000${index}`,
      fieldName: name,
      createdAt: "",
    });
    fakeServer(
      (request) =>
        request.path === "/app/api/devices"
          ? { body: [] }
          : { body: { account: testAccount } },
      {
        conflicts: [
          field(1, "North"),
          field(2, "South"),
          field(3, "East"),
          field(4, "West"),
          field(5, "Hill"),
        ],
      },
    );

    renderAt("/devices", <App />);

    const banner = await screen.findByRole("region", {
      name: "Conflicts in North, South, East, and 2 more fields",
    });
    expect(
      within(banner)
        .getAllByRole("link")
        .map((link) => link.textContent),
    ).toEqual(["North", "South", "East", "2 more fields"]);
    expect(
      within(banner).getByRole("link", { name: "2 more fields" }),
    ).toHaveAttribute("href", "/fields");
  });

  it("is not shown on the field list, which marks the fields in conflict (UI-03)", async () => {
    const requests = fakeServer(
      (request) =>
        request.path === "/app/api/fields"
          ? { body: [] }
          : { body: { account: testAccount } },
      {
        conflicts: [
          { conflictId: "c1", fieldId, fieldName: "North", createdAt: "" },
        ],
      },
    );

    renderAt("/fields", <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "Fields" }),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(requests.some((r) => r.path === "/app/api/fields")).toBe(true),
    );
    await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
    expect(
      screen.queryByRole("region", { name: /Conflict/ }),
    ).not.toBeInTheDocument();
    // Where the banner is not shown, the conflicts are not even asked for.
    expect(requests.some((r) => r.path === "/app/api/conflicts")).toBe(false);
  });

  it("shows a short notice on the field page that leads to the resolution", async () => {
    serverWithConflict(twoParts, () => ({ body: {} }));

    renderAt(`/fields/${fieldId}`, <App />);

    expect(
      await screen.findByText(
        "In conflict: Boundary and Guidance line “AB 1”.",
      ),
    ).toBeInTheDocument();
    // The choices are on their own page, so that the field page stays clear.
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Resolve the conflict" }),
    ).toHaveAttribute("href", `/fields/${fieldId}/conflicts/c1`);
    // The page shows the conflict itself, so the banner leaves this field out (UI-03).
    expect(
      screen.queryByRole("region", { name: /Conflict/ }),
    ).not.toBeInTheDocument();
  });

  it("mentions only other fields in the banner on a field's own pages (UI-03)", async () => {
    fakeServer(
      (request) => {
        if (request.path === `/app/api/fields/${fieldId}/conflicts`) {
          return { body: [twoParts] };
        }
        if (request.path === `/app/api/fields/${fieldId}/entries`) {
          return { body: { currentVersionId: "v3", entries: [] } };
        }
        if (request.path === `/app/api/fields/${fieldId}`) {
          return { body: detail };
        }
        return { body: { account: testAccount } };
      },
      {
        conflicts: [
          { conflictId: "c1", fieldId, fieldName: "North", createdAt: "" },
          {
            conflictId: "c2",
            fieldId: otherFieldId,
            fieldName: "South",
            createdAt: "",
          },
        ],
      },
    );

    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    const banner = await screen.findByRole("region", {
      name: "Conflict in another field: South",
    });
    expect(within(banner).getByRole("link", { name: "South" })).toHaveAttribute(
      "href",
      `/fields/${otherFieldId}/conflicts/c2`,
    );
    expect(
      within(banner).queryByRole("link", { name: "North" }),
    ).not.toBeInTheDocument();
  });

  it("shows no banner without conflicts", async () => {
    fakeServer(() => ({ body: { account: testAccount } }));

    renderAt("/settings", <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "Settings" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("region", { name: /Conflict/ }),
    ).not.toBeInTheDocument();
  });

  it("resolves a conflict with a choice for each part, none preselected (CON-04, CON-05, UI-08)", async () => {
    const requests = serverWithConflict(twoParts, () => ({
      body: { versionId: "v4", number: 4 },
    }));
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    // Both variants and what a conflict means are shown.
    expect(
      await screen.findByText(
        /Second tractor and Fendt 724 changed the same parts of this field independently/,
      ),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("region", { name: "Version 3 and version 2 on a map" }),
    ).toBeInTheDocument();
    const boundary = screen.getByRole("radiogroup", { name: "Boundary" });
    const line = screen.getByRole("radiogroup", {
      name: "Guidance line “AB 1”",
    });
    for (const radio of screen.getAllByRole("radio")) {
      expect(radio).not.toBeChecked();
    }
    // Without a later change, only the two variants can be chosen.
    expect(within(boundary).getAllByRole("radio")).toHaveLength(2);
    const resolve = screen.getByRole("button", { name: "Resolve conflict" });
    expect(resolve).toBeDisabled();

    await userEvent.click(
      within(boundary).getByRole("radio", { name: /Version 2 from Fendt 724/ }),
    );
    expect(resolve).toBeDisabled();
    await userEvent.click(
      within(line).getByRole("radio", {
        name: /Version 3 from Second tractor/,
      }),
    );
    await userEvent.click(resolve);
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "A new version with your choices becomes the current version.",
    );
    expect(dialog).toHaveTextContent(
      "Download the field again on every device",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Resolve conflict" }),
    );

    expect(
      await screen.findByText(
        "Conflict resolved. Version 4 is now the current version.",
      ),
    ).toBeInTheDocument();
    // Back on the field page.
    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "POST")?.body).toEqual({
      currentVersionId: "v3",
      choices: [
        { part: "Boundary", lineName: null, choice: "Other" },
        { part: "GuidanceLine", lineName: "AB 1", choice: "Upload" },
      ],
    });
  });

  it("offers the current value of a part changed again, and says when nothing changes", async () => {
    const requests = serverWithConflict(
      conflict([{ part: "Boundary", lineName: null, inUse: "Current" }]),
      () => ({ body: { versionId: null, number: null } }),
    );
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    const current = await screen.findByRole("radio", {
      name: /The current value \(changed again later\)/,
    });
    expect(current).toHaveAccessibleName(/In use/);
    await userEvent.click(current);
    await userEvent.click(
      screen.getByRole("button", { name: "Resolve conflict" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "The values in use stay as they are, and the conflict is closed.",
    );
    expect(dialog).not.toHaveTextContent("Download the field again");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Resolve conflict" }),
    );

    expect(
      await screen.findByText("Conflict resolved. The values in use stay."),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "POST")?.body).toEqual({
      currentVersionId: "v3",
      choices: [{ part: "Boundary", lineName: null, choice: "Current" }],
    });
  });

  it("clears the choices and shows the latest state when the field changed while the user was deciding", async () => {
    // After the refused resolution, the server has a later version that changed the boundary again.
    let changed = false;
    const requests = serverWithConflict(
      () =>
        changed
          ? conflict(
              [{ part: "Boundary", lineName: null, inUse: "Current" }],
              "v5",
            )
          : conflict([{ part: "Boundary", lineName: null, inUse: "Upload" }]),
      () => {
        changed = true;
        return { status: 409, body: { code: "FieldChanged" } };
      },
    );
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    await userEvent.click(
      await screen.findByRole("radio", { name: /Version 2 from Fendt 724/ }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Resolve conflict" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Resolve conflict",
      }),
    );

    expect(
      await screen.findByText(
        /The field changed while you were deciding\. The page now shows the latest state/,
      ),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument(),
    );
    // The latest state offers the later value, and the old choice is gone: it was made against values no longer current.
    expect(
      await screen.findByRole("radio", { name: /The current value/ }),
    ).toBeInTheDocument();
    for (const radio of screen.getAllByRole("radio")) {
      expect(radio).not.toBeChecked();
    }
    expect(
      screen.getByRole("button", { name: "Resolve conflict" }),
    ).toBeDisabled();
    expect(requests.filter((r) => r.method === "POST")).toHaveLength(1);
  });

  it("clears the choices when a refresh shows that the field changed, and sends the version the choices were made for", async () => {
    let version = "v3";
    const requests = serverWithConflict(
      () =>
        conflict(
          [
            {
              part: "Boundary",
              lineName: null,
              inUse: version === "v3" ? "Upload" : "Current",
            },
          ],
          version,
        ),
      () => ({ body: { versionId: "v6", number: 6 } }),
    );
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);
    await userEvent.click(
      await screen.findByRole("radio", { name: /Version 2 from Fendt 724/ }),
    );

    // Another device uploads meanwhile; the page refreshes when the window gets the focus again.
    version = "v5";
    focusManager.setFocused(false);
    focusManager.setFocused(true);

    expect(
      await screen.findByText(/your choices were cleared/),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("radio", { name: /Version 2 from Fendt 724/ }),
    ).not.toBeChecked();
    expect(
      screen.getByRole("button", { name: "Resolve conflict" }),
    ).toBeDisabled();

    await userEvent.click(
      screen.getByRole("radio", { name: /Version 2 from Fendt 724/ }),
    );
    expect(
      screen.queryByText(/your choices were cleared/),
    ).not.toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Resolve conflict" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Resolve conflict",
      }),
    );
    await waitFor(() =>
      expect(requests.find((r) => r.method === "POST")?.body).toEqual({
        currentVersionId: "v5",
        choices: [{ part: "Boundary", lineName: null, choice: "Other" }],
      }),
    );
    focusManager.setFocused(undefined);
  });

  it("shows the names to choose from in a name conflict, and names a line without a name", async () => {
    const named = conflict([
      { part: "Name", lineName: null, inUse: "Upload" },
      { part: "GuidanceLine", lineName: "", inUse: "Upload" },
    ]);
    serverWithConflict(
      {
        ...named,
        upload: { ...named.upload, state: { ...state, name: "North B" } },
        other: { ...named.other, state: { ...state, name: "North A" } },
      },
      () => ({ body: {} }),
    );
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    const name = await screen.findByRole("radiogroup", { name: "Name" });
    expect(
      within(name).getByRole("radio", {
        name: /Version 3 from Second tractor/,
      }),
    ).toHaveAccessibleDescription("“North B”");
    expect(
      within(name).getByRole("radio", { name: /Version 2 from Fendt 724/ }),
    ).toHaveAccessibleDescription("“North A”");
    expect(
      screen.getByRole("radiogroup", { name: "Guidance line without name" }),
    ).toBeInTheDocument();
  });

  it("explains that a field in the trash is restored before its conflict is resolved", async () => {
    serverWithConflict(twoParts, () => ({ body: {} }), {
      ...detail,
      trashedAt: "2026-11-17T11:00:00+00:00",
    });
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    expect(
      await screen.findByText(
        "This field is in the trash. Restore it from the trash to resolve the conflict.",
      ),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Resolve conflict" }),
    ).not.toBeInTheDocument();
  });

  it("says so when the conflict was already resolved elsewhere", async () => {
    serverWithConflict(
      conflict([{ part: "Boundary", lineName: null, inUse: "Upload" }]),
      () => ({ status: 409, body: { code: "AlreadyResolved" } }),
    );
    renderAt(`/fields/${fieldId}/conflicts/c1`, <App />);

    await userEvent.click(
      await screen.findByRole("radio", { name: /Version 2 from Fendt 724/ }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Resolve conflict" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Resolve conflict",
      }),
    );

    expect(
      await screen.findByText(/This conflict was already resolved/),
    ).toBeInTheDocument();
  });
});
