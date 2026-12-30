import { screen, waitFor, within } from "@testing-library/react";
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
  FieldMap: ({
    label,
    state: solid,
    others = [],
  }: {
    label: string;
    state?: { guidanceLines: { points: { lat: number }[] }[] };
    others?: { guidanceLines: { points: { lat: number }[] }[] }[];
  }) => (
    // Which variant's line is drawn solid and which dashed, by its latitude.
    <section aria-label={label}>
      {`solid ${solid?.guidanceLines.map((line) => line.points[0]?.lat).join() ?? ""}, dashed ${others.flatMap((other) => other.guidanceLines.map((line) => line.points[0]?.lat)).join()}`}
    </section>
  ),
}));

const fieldId = "0195a1b2-0000-7000-8000-0000000000f1";
const otherFieldId = "0195a1b2-0000-7000-8000-0000000000f2";

const state = {
  name: "North",
  origin: { lat: 47, lon: 8 },
  boundary: null,
  guidanceLines: [] as {
    name: string;
    type: string;
    points: { lat: number; lon: number }[];
  }[],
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
      if (
        request.path === `/app/api/farms/farm-1/fields/${fieldId}/conflicts`
      ) {
        return {
          body: [
            typeof fieldConflict === "function"
              ? fieldConflict()
              : fieldConflict,
          ],
        };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${fieldId}/entries`) {
        return { body: { currentVersionId: "v3", entries: [] } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${fieldId}`) {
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
  it("counts the open conflicts in the bell of every page (UI-03)", async () => {
    fakeServer(() => ({ body: { account: testAccount } }), {
      conflicts: [
        { conflictId: "c1", fieldId, fieldName: "North", createdAt: "" },
        {
          conflictId: "c2",
          fieldId: otherFieldId,
          fieldName: "South",
          createdAt: "",
        },
      ],
    });

    renderAt("/farms/farm-1/fields", <App />);

    expect(
      await screen.findByRole("button", {
        name: "Needs your attention: 2 things",
      }),
    ).toBeInTheDocument();
    // Shown on every page, so not announced as an alert on each page load.
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("shows no count without conflicts (UI-03)", async () => {
    fakeServer(() => ({ body: { account: testAccount } }));

    renderAt("/farms/farm-1/fields", <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "Fields" }),
    ).toBeInTheDocument();
    expect(
      await screen.findByRole("button", { name: "Needs your attention" }),
    ).toBeInTheDocument();
    const navigation = screen.getByRole("navigation", {
      name: "Main navigation",
    });
    expect(
      within(navigation).getByRole("link", { name: "Fields" }),
    ).toBeInTheDocument();
  });

  it("shows a card on the field page that leads to the resolution", async () => {
    serverWithConflict(twoParts, () => ({ body: {} }));

    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    expect(
      await screen.findByRole("region", {
        name: "In conflict: boundary and guidance line “AB 1”",
      }),
    ).toBeInTheDocument();
    // The choices are on their own page, so that the field page stays clear.
    expect(screen.queryByRole("radio")).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Resolve" })).toHaveAttribute(
      "href",
      `/farms/farm-1/fields/${fieldId}/conflicts/c1`,
    );
  });

  it("shows both versions on the map, conflicts before uploads to check, and makes way for a comparison", async () => {
    const withLine = (lat: number) => ({
      ...state,
      guidanceLines: [{ name: "AB 1", type: "AB", points: [{ lat, lon: 8 }] }],
    });
    const open = conflict([
      { part: "GuidanceLine", lineName: "AB 1", inUse: "Upload" },
    ]);
    const version = {
      id: "v1",
      number: 1,
      createdAt: "2026-11-17T08:00:00+00:00",
      deviceId: "d1",
      deviceName: "Fendt 724",
      kind: "Upload",
      restoredVersionNumber: null,
      changes: [],
    };
    fakeServer((request) => {
      switch (request.path) {
        case `/app/api/farms/farm-1/fields/${fieldId}`:
          return {
            body: {
              ...detail,
              state: withLine(3),
              history: [{ versions: [version] }],
            },
          };
        case `/app/api/farms/farm-1/fields/${fieldId}/conflicts`:
          return {
            body: [
              {
                ...open,
                upload: { ...open.upload, state: withLine(3) },
                other: { ...open.other, state: withLine(2) },
              },
            ],
          };
        case `/app/api/farms/farm-1/fields/${fieldId}/entries`:
          return {
            body: {
              currentVersionId: "v3",
              entries: [
                {
                  receiptId: "r1",
                  kind: "Notice",
                  receivedAt: "2026-11-17T10:00:00+00:00",
                  deviceId: "d2",
                  deviceName: "Second tractor",
                  parts: [{ part: "Field", lineName: null, outdated: false }],
                  versionNumber: 3,
                  otherVersionId: null,
                  otherVersionNumber: null,
                  canRestoreVariant: false,
                  canApply: false,
                  linesAdded: false,
                  canMoveToTrash: false,
                },
              ],
            },
          };
        case `/app/api/farms/farm-1/fields/${fieldId}/versions/v1`:
          return {
            body: {
              ...version,
              state: withLine(1),
              area: 0,
              differencesToCurrent: [],
            },
          };
        default:
          return { body: { account: testAccount } };
      }
    });
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    const name = "Guidance line “AB 1” is in conflict";
    const card = await screen.findByRole("region", { name });
    expect(card).toHaveTextContent("1 of 2");
    expect(
      within(card).getByText("Second tractor, in use now"),
    ).toBeInTheDocument();
    expect(within(card).getByText("Fendt 724")).toBeInTheDocument();
    const map = await screen.findByRole("region", { name: "Map of North" });
    expect(map).toHaveTextContent("solid 3, dashed 2");

    // The card explains the map, so it goes while the map shows an earlier version.
    await userEvent.click(
      screen.getByRole("button", { name: /Field created/ }),
    );
    await waitFor(() => expect(map).toHaveTextContent("solid 1, dashed"));
    expect(screen.queryByRole("region", { name })).not.toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Back to the current one" }),
    );
    expect(await screen.findByRole("region", { name })).toBeInTheDocument();
    expect(map).toHaveTextContent("solid 3, dashed 2");
  });

  it("resolves a conflict with a choice for each part, none preselected (CON-04, CON-05, UI-08)", async () => {
    const line1 = (lat: number) => ({
      ...state,
      guidanceLines: [{ name: "AB 1", type: "AB", points: [{ lat, lon: 8 }] }],
    });
    const requests = serverWithConflict(
      {
        ...twoParts,
        upload: { ...twoParts.upload, state: line1(48) },
        other: { ...twoParts.other, state: line1(49) },
      },
      () => ({ body: { versionId: "v4", number: 4 } }),
      { ...detail, state: line1(48) },
    );
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);

    // Both variants and what a conflict means are shown.
    expect(
      await screen.findByText(
        /Second tractor and Fendt 724 changed the same parts independently/,
      ),
    ).toBeInTheDocument();
    const map = await screen.findByRole("region", {
      name: "The versions of North on a map",
    });
    // Without a choice, the version in use is solid.
    expect(map).toHaveTextContent("solid 48, dashed 49");
    const boundary = screen.getByRole("radiogroup", { name: "Boundary" });
    const line = screen.getByRole("radiogroup", {
      name: "Guidance line “AB 1”",
    });
    for (const radio of screen.getAllByRole("radio")) {
      expect(radio).not.toBeChecked();
    }
    // Without a later change, only the two variants can be chosen.
    expect(within(boundary).getAllByRole("radio")).toHaveLength(2);
    // The button says what is missing.
    const missing = () =>
      screen.queryByRole("button", { name: "Choose for each part first" });
    expect(missing()).toBeDisabled();

    await userEvent.click(
      within(boundary).getByRole("radio", { name: /^Fendt 724/ }),
    );
    expect(missing()).toBeDisabled();
    // The map follows every choice.
    await userEvent.click(
      within(line).getByRole("radio", { name: /Fendt 724/ }),
    );
    expect(map).toHaveTextContent("solid 49, dashed 48");
    await userEvent.click(
      within(line).getByRole("radio", {
        name: /^Second tractor/,
      }),
    );
    expect(map).toHaveTextContent("solid 48, dashed 49");
    await userEvent.click(
      screen.getByRole("button", { name: "Keep this choice" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "A new version with your choices becomes the current version.",
    );
    expect(dialog).toHaveTextContent(
      "Download the field again on every device",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Keep this choice" }),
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
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);

    const current = await screen.findByRole("radio", {
      name: /^Changed again later/,
    });
    expect(current).toHaveAccessibleName(/in use now/);
    await userEvent.click(current);
    await userEvent.click(
      screen.getByRole("button", { name: "Keep this choice" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "The values in use stay as they are, and the conflict is closed.",
    );
    expect(dialog).not.toHaveTextContent("Download the field again");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Keep this choice" }),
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
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);

    await userEvent.click(
      await screen.findByRole("radio", { name: /^Fendt 724/ }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Keep this choice" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Keep this choice",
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
      await screen.findByRole("radio", { name: /^Changed again later/ }),
    ).toBeInTheDocument();
    for (const radio of screen.getAllByRole("radio")) {
      expect(radio).not.toBeChecked();
    }
    expect(
      screen.getByRole("button", { name: "Choose a version first" }),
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
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);
    await userEvent.click(
      await screen.findByRole("radio", { name: /^Fendt 724/ }),
    );

    // Another device uploads meanwhile; the page refreshes when the window gets the focus again.
    version = "v5";
    focusManager.setFocused(false);
    focusManager.setFocused(true);

    expect(
      await screen.findByText(/your choices were cleared/),
    ).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: /^Fendt 724/ })).not.toBeChecked();
    expect(
      screen.getByRole("button", { name: "Choose a version first" }),
    ).toBeDisabled();

    await userEvent.click(screen.getByRole("radio", { name: /^Fendt 724/ }));
    expect(
      screen.queryByText(/your choices were cleared/),
    ).not.toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Keep this choice" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Keep this choice",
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
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);

    const name = await screen.findByRole("radiogroup", { name: "Name" });
    expect(
      within(name).getByRole("radio", {
        name: /^Second tractor/,
      }),
    ).toHaveAccessibleName(/“North B”/);
    expect(
      within(name).getByRole("radio", { name: /^Fendt 724/ }),
    ).toHaveAccessibleName(/“North A”/);
    expect(
      screen.getByRole("radiogroup", { name: "Guidance line without name" }),
    ).toBeInTheDocument();
  });

  it("explains that a field in the trash is restored before its conflict is resolved", async () => {
    serverWithConflict(twoParts, () => ({ body: {} }), {
      ...detail,
      trashedAt: "2026-11-17T11:00:00+00:00",
    });
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);

    expect(
      await screen.findByText(
        "This field is in the trash. Restore it from the trash to resolve the conflict.",
      ),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /Keep this choice|first/ }),
    ).not.toBeInTheDocument();
  });

  it("says so when the conflict was already resolved elsewhere", async () => {
    serverWithConflict(
      conflict([{ part: "Boundary", lineName: null, inUse: "Upload" }]),
      () => ({ status: 409, body: { code: "AlreadyResolved" } }),
    );
    renderAt(`/farms/farm-1/fields/${fieldId}/conflicts/c1`, <App />);

    await userEvent.click(
      await screen.findByRole("radio", { name: /^Fendt 724/ }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Keep this choice" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Keep this choice",
      }),
    );

    expect(
      await screen.findByText(/This conflict was already resolved/),
    ).toBeInTheDocument();
  });
});
