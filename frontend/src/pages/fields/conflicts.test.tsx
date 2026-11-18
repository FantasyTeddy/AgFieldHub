import { screen, waitFor, within } from "@testing-library/react";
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
  trashedAt: null,
  openConflicts: 1,
  history: [],
};

function conflict(
  parts: { part: string; lineName: string | null; inUse: string }[],
) {
  return {
    id: "c1",
    createdAt: "2026-11-17T10:00:00+00:00",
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
  fieldConflict: ReturnType<typeof conflict>,
  resolve: (request: ReceivedRequest) => { status?: number; body: unknown },
) {
  return fakeServer(
    (request) => {
      if (request.method === "POST" && request.path.endsWith("/resolve")) {
        return resolve(request);
      }
      if (request.path === `/app/api/fields/${fieldId}/conflicts`) {
        return { body: [fieldConflict] };
      }
      if (request.path === `/app/api/fields/${fieldId}`) {
        return { body: detail };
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
  it("shows a banner on every page that links to the field in conflict (UI-03)", async () => {
    fakeServer(() => ({ body: { account: testAccount } }), {
      conflicts: [
        { conflictId: "c1", fieldId, fieldName: "North", createdAt: "" },
        { conflictId: "c2", fieldId, fieldName: "North", createdAt: "" },
      ],
    });

    renderAt("/settings", <App />);

    const banner = await screen.findByRole("alert");
    expect(banner).toHaveTextContent("The field “North” has a conflict");
    expect(
      within(banner).getByRole("link", { name: "Open the field" }),
    ).toHaveAttribute("href", `/fields/${fieldId}`);
  });

  it("links to the field list when several fields have conflicts (UI-03)", async () => {
    fakeServer(
      (request) =>
        request.path === "/app/api/devices"
          ? { body: [] }
          : { body: { account: testAccount } },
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

    renderAt("/devices", <App />);

    const banner = await screen.findByRole("alert");
    expect(banner).toHaveTextContent("2 fields have conflicts");
    expect(
      within(banner).getByRole("link", { name: "Show fields" }),
    ).toHaveAttribute("href", "/fields");
  });

  it("shows no banner without conflicts", async () => {
    fakeServer(() => ({ body: { account: testAccount } }));

    renderAt("/settings", <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "Settings" }),
    ).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("resolves a conflict with a choice for each part, none preselected (CON-04, CON-05, UI-08)", async () => {
    const requests = serverWithConflict(twoParts, () => ({
      body: { versionId: "v4", number: 4 },
    }));
    renderAt(`/fields/${fieldId}`, <App />);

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
    renderAt(`/fields/${fieldId}`, <App />);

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

  it("shows the latest state when the field changed while the user was deciding", async () => {
    const requests = serverWithConflict(
      conflict([{ part: "Boundary", lineName: null, inUse: "Upload" }]),
      () => ({ status: 409, body: { code: "FieldChanged" } }),
    );
    renderAt(`/fields/${fieldId}`, <App />);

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
    // The field and its conflicts were loaded again.
    const post = requests.findIndex((r) => r.method === "POST");
    await waitFor(() =>
      expect(
        requests
          .slice(post)
          .some((r) => r.path === `/app/api/fields/${fieldId}/conflicts`),
      ).toBe(true),
    );
  });
});
