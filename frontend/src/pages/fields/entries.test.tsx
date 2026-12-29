import { act, screen, waitFor, within } from "@testing-library/react";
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
  FieldMap: ({ label, others = [] }: { label: string; others?: object[] }) => (
    <section aria-label={label}>{`${others.length} dashed`}</section>
  ),
}));

const fieldId = "0195a1b2-0000-7000-8000-0000000000f1";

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
  openConflicts: 0,
  history: [],
};

const notice = {
  receiptId: "r1",
  kind: "Notice",
  receivedAt: "2026-11-17T10:00:00+00:00",
  deviceId: "d2",
  deviceName: "Second tractor",
  parts: [
    { part: "Boundary", lineName: null, outdated: false, change: "Changed" },
  ],
  versionNumber: 3,
  otherVersionId: "v2",
  otherVersionNumber: 2,
  canRestoreVariant: true,
  canApply: false,
  linesAdded: false,
};

const attention = {
  receiptId: "r2",
  kind: "Attention",
  receivedAt: "2026-11-17T11:00:00+00:00",
  deviceId: "d1",
  deviceName: "Fendt 724",
  parts: [
    { part: "Boundary", lineName: null, outdated: true, change: "Changed" },
    {
      part: "GuidanceLine",
      lineName: "AB 1",
      outdated: false,
      change: "Removed",
    },
  ],
  versionNumber: 3,
  otherVersionId: null,
  otherVersionNumber: null,
  canRestoreVariant: false,
  canApply: true,
  linesAdded: false,
};

/** A server with a field and the given entries. Actions are answered by the given function. */
function serverWithEntries(
  entries: unknown[],
  answer: (request: ReceivedRequest) => {
    status?: number;
    body: unknown;
  } = () => ({
    body: { versionId: "v4", number: 4 },
  }),
) {
  return fakeServer((request) => {
    if (request.method === "POST") {
      return answer(request);
    }
    if (request.path === `/app/api/fields/${fieldId}/entries`) {
      return { body: { currentVersionId: "v3", entries } };
    }
    if (request.path.endsWith("/state")) {
      return { body: state };
    }
    if (request.path === `/app/api/fields/${fieldId}`) {
      return { body: detail };
    }
    return { body: { account: testAccount } };
  });
}

describe("notices and attention entries", () => {
  it("explains each entry and its parts, including parts changed again since (CON-06, UI-08)", async () => {
    serverWithEntries([attention, notice]);

    renderAt(`/fields/${fieldId}`, <App />);

    const section = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    const [first, second] = within(section).getAllByRole("listitem");
    expect(first).toHaveTextContent("Not applied: upload from Fendt 724");
    expect(first).toHaveTextContent(
      "This upload has different values than the field.",
    );
    // What the upload did to the part.
    expect(first).toHaveTextContent(
      "In the upload: Guidance line “AB 1” removed",
    );
    expect(first).toHaveTextContent(
      "Changed again since: Boundary. Only the other parts are restored or used.",
    );
    expect(second).toHaveTextContent("Second tractor replaced another change");
    expect(second).toHaveTextContent(
      "Version 3, the upload, is in use now. The replaced change is in version 2.",
    );
    expect(
      within(first).getByRole("button", { name: "Use the uploaded values" }),
    ).toBeInTheDocument();
    expect(
      within(second).getByRole("button", {
        name: "Restore the replaced version",
      }),
    ).toBeInTheDocument();
  });

  it("shows nothing when there are no entries", async () => {
    const requests = serverWithEntries([]);

    renderAt(`/fields/${fieldId}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    // Only once the entries have been loaded and rendered does their absence mean anything.
    await waitFor(() =>
      expect(
        requests.some((r) => r.path === `/app/api/fields/${fieldId}/entries`),
      ).toBe(true),
    );
    await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
    expect(
      screen.queryByRole("region", { name: "Needs your attention" }),
    ).not.toBeInTheDocument();
  });

  it("confirms a notice without a dialog, as it changes nothing", async () => {
    const requests = serverWithEntries([notice], () => ({
      body: { versionId: null, number: null },
    }));
    renderAt(`/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Keep the upload" }),
    );

    expect(await screen.findByText("Upload kept.")).toBeInTheDocument();
    const post = requests.find((r) => r.method === "POST");
    expect(post?.path).toBe(
      `/app/api/fields/${fieldId}/entries/r1/Notice/handle`,
    );
    expect(post?.body).toEqual({ action: "Confirmed", currentVersionId: "v3" });
  });

  it("restores the replaced variant after a confirmation", async () => {
    const requests = serverWithEntries([notice]);
    renderAt(`/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Restore the replaced version",
      }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "A new version undoes these changes of the upload and takes the values of version 2 again: Boundary changed. Earlier versions stay in the history.",
    );
    expect(dialog).toHaveTextContent(
      "Download the field again on every device",
    );
    await userEvent.click(
      within(dialog).getByRole("button", {
        name: "Restore the replaced version",
      }),
    );

    expect(
      await screen.findByText("Replaced version restored as version 4."),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "POST")?.body).toEqual({
      action: "VariantRestored",
      currentVersionId: "v3",
    });
  });

  it("applies an attention entry after a confirmation", async () => {
    const requests = serverWithEntries([attention]);
    renderAt(`/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Use the uploaded values" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "A new version takes these changes from the upload of Fendt 724: Guidance line “AB 1” removed.",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Use the uploaded values" }),
    );

    expect(
      await screen.findByText(
        "The uploaded values are now in use, as version 4.",
      ),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "POST")?.body).toEqual({
      action: "Applied",
      currentVersionId: "v3",
    });
  });

  it("confirms all entries the user saw", async () => {
    const requests = serverWithEntries([attention, notice], () => ({
      body: { handled: 2 },
    }));
    renderAt(`/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Mark all as checked" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Mark all 2 uploads as checked?",
    });
    expect(dialog).toHaveTextContent(
      "The field stays as it is now. These uploads are no longer shown under “To check”.",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Mark all as checked" }),
    );

    expect(await screen.findByText("2 uploads checked.")).toBeInTheDocument();
    const post = requests.find((r) => r.method === "POST");
    expect(post?.path).toBe(`/app/api/fields/${fieldId}/entries/confirm-all`);
    expect(post?.body).toEqual({
      entries: [
        { receiptId: "r2", kind: "Attention" },
        { receiptId: "r1", kind: "Notice" },
      ],
    });
  });

  it("only confirms a field restored from the trash by an upload (DEL-02)", async () => {
    serverWithEntries([
      {
        ...notice,
        parts: [{ part: "Field", lineName: null, outdated: false }],
        otherVersionId: null,
        otherVersionNumber: null,
        canRestoreVariant: false,
      },
    ]);
    renderAt(`/fields/${fieldId}`, <App />);

    expect(
      await screen.findByText(
        "Second tractor uploaded this field while it was in the trash, which restored it.",
      ),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Keep the upload" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Restore the replaced version" }),
    ).not.toBeInTheDocument();
  });

  it("explains added lines of a shared name, which can only be confirmed (ADR-0033)", async () => {
    serverWithEntries([
      {
        ...notice,
        parts: [
          {
            part: "GuidanceLine",
            lineName: "AB",
            outdated: false,
            change: "Changed",
          },
        ],
        canRestoreVariant: false,
        linesAdded: true,
      },
    ]);
    renderAt(`/fields/${fieldId}`, <App />);

    const section = await screen.findByRole("region", {
      name: "Needs your attention",
    });
    const card = within(section).getByRole("listitem");
    expect(card).toHaveTextContent("Second tractor added guidance lines");
    expect(card).toHaveTextContent(
      "The older lines were kept and may be obsolete.",
    );
    expect(within(card).getAllByRole("button")).toHaveLength(1);
    // The title is the button's description.
    expect(
      within(card).getByRole("button", { name: "Keep the upload" }),
    ).toHaveAccessibleDescription("Second tractor added guidance lines");
  });

  it("tells screen readers which entry each button belongs to (NFR-09)", async () => {
    serverWithEntries([attention, notice]);
    renderAt(`/fields/${fieldId}`, <App />);

    expect(
      await screen.findByRole("button", { name: "Keep the upload" }),
    ).toHaveAccessibleDescription("Second tractor replaced another change");
    expect(
      screen.getByRole("button", { name: "Use the uploaded values" }),
    ).toHaveAccessibleDescription("Not applied: upload from Fendt 724");
  });

  it("does not mention parts changed again when nothing can be restored", async () => {
    serverWithEntries([
      {
        ...notice,
        parts: [
          { part: "Field", lineName: null, outdated: false, change: null },
          {
            part: "Boundary",
            lineName: null,
            outdated: true,
            change: "Changed",
          },
        ],
        canRestoreVariant: false,
      },
    ]);
    renderAt(`/fields/${fieldId}`, <App />);

    expect(
      await screen.findByText(/uploaded this field while it was in the trash/),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Changed again since/)).not.toBeInTheDocument();
  });

  it("shows the replaced variant on the map beside it, until it is hidden again", async () => {
    const requests = serverWithEntries([notice]);
    renderAt(`/fields/${fieldId}`, <App />);
    const map = await screen.findByRole("region", { name: "Map of North" });
    expect(map).toHaveTextContent("0 dashed");

    const show = await screen.findByRole("button", { name: "Show on map" });
    expect(show).toHaveAttribute("aria-pressed", "false");
    await userEvent.click(show);

    await waitFor(() => expect(map).toHaveTextContent("1 dashed"));
    expect(show).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByText("Version 2 (replaced)")).toBeInTheDocument();
    expect(
      requests.some(
        (r) => r.path === `/app/api/fields/${fieldId}/entries/r1/Notice/state`,
      ),
    ).toBe(true);

    await userEvent.click(show);
    expect(map).toHaveTextContent("0 dashed");
    expect(screen.queryByText("Version 2 (replaced)")).not.toBeInTheDocument();
  });

  it("ends the comparison on the map with the entry", async () => {
    let entries: unknown[] = [notice];
    fakeServer((request) => {
      if (request.method === "POST") {
        entries = [];
        return { body: { versionId: null, number: null } };
      }
      if (request.path === `/app/api/fields/${fieldId}/entries`) {
        return { body: { currentVersionId: "v3", entries } };
      }
      if (request.path.endsWith("/state")) {
        return { body: state };
      }
      return request.path === `/app/api/fields/${fieldId}`
        ? { body: detail }
        : { body: { account: testAccount } };
    });
    renderAt(`/fields/${fieldId}`, <App />);
    const map = await screen.findByRole("region", { name: "Map of North" });
    await userEvent.click(
      await screen.findByRole("button", { name: "Show on map" }),
    );
    await waitFor(() => expect(map).toHaveTextContent("1 dashed"));

    await userEvent.click(
      screen.getByRole("button", { name: "Keep the upload" }),
    );
    await waitFor(() => expect(map).toHaveTextContent("0 dashed"));
    expect(screen.queryByText("Version 2 (replaced)")).not.toBeInTheDocument();
  });

  it("refreshes and says so when the upload was checked elsewhere", async () => {
    const requests = serverWithEntries([notice], () => ({
      status: 409,
      body: { code: "AlreadyHandled" },
    }));
    renderAt(`/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Keep the upload" }),
    );

    expect(
      await screen.findByText(/This upload was already checked/),
    ).toBeInTheDocument();
    const post = requests.findIndex((r) => r.method === "POST");
    await waitFor(() =>
      expect(
        requests
          .slice(post)
          .some((r) => r.path === `/app/api/fields/${fieldId}/entries`),
      ).toBe(true),
    );
  });
});
