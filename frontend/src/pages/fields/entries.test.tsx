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
  FieldMap: ({
    label,
    others = [],
  }: {
    label: string;
    others?: { boundary: unknown; guidanceLines: { name: string }[] }[];
  }) => (
    <section aria-label={label}>
      {`${others.length} dashed: `}
      {others.map((other) =>
        [
          ...(other.boundary ? ["boundary"] : []),
          ...other.guidanceLines.map((line) => line.name),
        ].join(", "),
      )}
    </section>
  ),
}));

const fieldId = "0195a1b2-0000-7000-8000-0000000000f1";

const state = {
  name: "North",
  origin: { lat: 47, lon: 8 },
  boundary: null,
  guidanceLines: [],
};

const replaced = {
  ...state,
  boundary: {
    outer: [
      { lat: 47, lon: 8 },
      { lat: 47, lon: 8.001 },
      { lat: 47.001, lon: 8 },
    ],
    holes: [],
  },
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
  field: object = detail,
  entryState: object = replaced,
) {
  return fakeServer((request) => {
    if (request.method === "POST") {
      return answer(request);
    }
    if (request.path === `/app/api/farms/farm-1/fields/${fieldId}/entries`) {
      return { body: { currentVersionId: "v3", entries } };
    }
    if (request.path.endsWith("/state")) {
      return { body: entryState };
    }
    if (request.path === `/app/api/farms/farm-1/fields/${fieldId}`) {
      return { body: field };
    }
    return { body: { account: testAccount } };
  });
}

describe("notices and attention entries", () => {
  it("explains each entry and its parts, one at a time, including parts changed again since (CON-06, UI-08)", async () => {
    serverWithEntries([attention, notice]);

    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    const first = await screen.findByRole("region", {
      name: "Not applied: upload from Fendt 724",
    });
    expect(first).toHaveTextContent(
      "AgFieldHub could not tell whether the different values are on purpose, so it kept the current values.",
    );
    // What the upload did to the part.
    expect(first).toHaveTextContent(
      /In the upload \(.*2026.*\): Guidance line “AB 1” removed/,
    );
    expect(first).toHaveTextContent(
      "Changed again since: Boundary. Only the other parts are restored or used.",
    );
    expect(first).toHaveTextContent("1 of 2");
    expect(
      within(first).getByRole("button", { name: "Use the uploaded values" }),
    ).toBeInTheDocument();

    await userEvent.click(within(first).getByRole("button", { name: "Next" }));
    const second = await screen.findByRole("region", {
      name: "Second tractor replaced another change",
    });
    expect(second).toHaveTextContent(/In the upload \(.*\): Boundary changed/);
    expect(second).toHaveTextContent("2 of 2");
    expect(
      within(second).getByRole("button", {
        name: "Restore the replaced version",
      }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("region", { name: /^Not applied/ }),
    ).not.toBeInTheDocument();
  });

  it("draws only the parts that have not changed again since", async () => {
    serverWithEntries([attention], undefined, detail, {
      ...replaced,
      guidanceLines: [{ name: "AB 1", type: "AB", points: [] }],
    });

    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    // The boundary of the upload is outdated.
    expect(await screen.findByText(/1 dashed: AB 1$/)).toBeInTheDocument();
  });

  it("keeps the focus on the arrow while stepping, and says what is shown (NFR-09)", async () => {
    serverWithEntries([attention, notice]);
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    await userEvent.click(await screen.findByRole("button", { name: "Next" }));

    await screen.findByRole("region", { name: /^Second tractor/ });
    expect(screen.getByRole("button", { name: "Next" })).toHaveFocus();
    expect(
      screen.getByText("2 of 2: Second tractor replaced another change"),
    ).toBeInTheDocument();
  });

  it("moves the focus to the next card after an action, and to the heading after the last (NFR-09)", async () => {
    const open: { receiptId: string }[] = [attention, notice];
    serverWithEntries(open, (request) => {
      open.splice(
        open.findIndex((entry) => request.path.includes(entry.receiptId)),
        1,
      );
      return { body: { versionId: null, number: null } };
    });
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Keep the current values" }),
    );
    await waitFor(() =>
      expect(
        screen.getByRole("heading", { level: 2, name: /^Second tractor/ }),
      ).toHaveFocus(),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Keep the upload" }),
    );
    await waitFor(() =>
      expect(screen.getByRole("heading", { level: 1 })).toHaveFocus(),
    );
  });

  it("keeps the card and its open dialog when another upload arrives", async () => {
    const open: object[] = [notice];
    serverWithEntries(open);
    const { queryClient } = renderAt(
      `/farms/farm-1/fields/${fieldId}`,
      <App />,
    );
    await userEvent.click(
      await screen.findByRole("button", {
        name: "Restore the replaced version",
      }),
    );
    await screen.findByRole("dialog");

    // The newest comes first.
    open.unshift(attention);
    await act(() => queryClient.invalidateQueries());

    expect(await screen.findByText("2 of 2")).toBeInTheDocument();
    expect(screen.getByRole("dialog")).toBeInTheDocument();
    expect(
      screen.queryByRole("region", { name: /^Not applied/, hidden: true }),
    ).not.toBeInTheDocument();
  });

  it("names whose change the upload replaced: the last one to the same parts", async () => {
    const version = (
      number: number,
      deviceName: string | null,
      part: string,
    ) => ({
      versions: [
        {
          id: `v${number}`,
          number,
          createdAt: "2026-11-17T09:00:00+00:00",
          deviceId: deviceName,
          deviceName,
          kind: "Upload",
          restoredVersionNumber: null,
          changes: [{ part, lineName: null, change: "Changed" }],
        },
      ],
    });
    const show = async (history: unknown[], title: string) => {
      serverWithEntries([notice], undefined, { ...detail, history });
      const view = renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);
      expect(
        await screen.findByRole("region", { name: title }),
      ).toBeInTheDocument();
      view.unmount();
    };
    // Version 2 is the one before the upload, but it changed another part.
    await show(
      [
        version(3, "Second tractor", "Boundary"),
        version(2, "Claas", "Name"),
        version(1, "Fendt 724", "Boundary"),
      ],
      "Second tractor replaced a change of Fendt 724",
    );
    await show(
      [version(3, "Second tractor", "Boundary"), version(2, null, "Boundary")],
      "Second tractor replaced a change made in the web interface",
    );
  });

  it("shows nothing when there are no entries", async () => {
    const requests = serverWithEntries([]);

    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    // Only once the entries have been loaded and rendered does their absence mean anything.
    await waitFor(() =>
      expect(
        requests.some(
          (r) => r.path === `/app/api/farms/farm-1/fields/${fieldId}/entries`,
        ),
      ).toBe(true),
    );
    await act(() => new Promise((resolve) => setTimeout(resolve, 50)));
    expect(
      screen.queryByRole("button", { name: "Keep the upload" }),
    ).not.toBeInTheDocument();
  });

  it("confirms a notice without a dialog, as it changes nothing", async () => {
    const requests = serverWithEntries([notice], () => ({
      body: { versionId: null, number: null },
    }));
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Keep the upload" }),
    );

    expect(await screen.findByText("Upload kept.")).toBeInTheDocument();
    const post = requests.find((r) => r.method === "POST");
    expect(post?.path).toBe(
      `/app/api/farms/farm-1/fields/${fieldId}/entries/r1/Notice/handle`,
    );
    expect(post?.body).toEqual({ action: "Confirmed", currentVersionId: "v3" });
  });

  it("restores the replaced variant after a confirmation", async () => {
    const requests = serverWithEntries([notice]);
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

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
    expect(post?.path).toBe(
      `/app/api/farms/farm-1/fields/${fieldId}/entries/confirm-all`,
    );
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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    expect(
      await screen.findByText(
        "Second tractor uploaded this field while it was in the trash, which restored it",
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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    const card = await screen.findByRole("region", {
      name: "Second tractor added guidance lines",
    });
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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    expect(
      await screen.findByRole("button", { name: "Use the uploaded values" }),
    ).toHaveAccessibleDescription("Not applied: upload from Fendt 724");
    await userEvent.click(screen.getByRole("button", { name: "Previous" }));
    expect(
      await screen.findByRole("button", { name: "Keep the upload" }),
    ).toHaveAccessibleDescription("Second tractor replaced another change");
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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

    expect(
      await screen.findByText(/uploaded this field while it was in the trash/),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Changed again since/)).not.toBeInTheDocument();
  });

  it("shows the replaced variant dashed on the map, with a key in the card", async () => {
    const requests = serverWithEntries([notice]);
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);
    const map = await screen.findByRole("region", { name: "Map of North" });

    await waitFor(() => expect(map).toHaveTextContent("1 dashed"));
    const card = screen.getByRole("region", {
      name: "Second tractor replaced another change",
    });
    expect(
      within(card).getByText("Second tractor, in use now"),
    ).toBeInTheDocument();
    expect(within(card).getByText("Version 2 (replaced)")).toBeInTheDocument();
    expect(
      requests.some(
        (r) =>
          r.path ===
          `/app/api/farms/farm-1/fields/${fieldId}/entries/r1/Notice/state`,
      ),
    ).toBe(true);
  });

  it("ends the comparison on the map with the entry", async () => {
    let entries: unknown[] = [notice];
    fakeServer((request) => {
      if (request.method === "POST") {
        entries = [];
        return { body: { versionId: null, number: null } };
      }
      if (request.path === `/app/api/farms/farm-1/fields/${fieldId}/entries`) {
        return { body: { currentVersionId: "v3", entries } };
      }
      if (request.path.endsWith("/state")) {
        return { body: state };
      }
      return request.path === `/app/api/farms/farm-1/fields/${fieldId}`
        ? { body: detail }
        : { body: { account: testAccount } };
    });
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);
    const map = await screen.findByRole("region", { name: "Map of North" });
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
    renderAt(`/farms/farm-1/fields/${fieldId}`, <App />);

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
          .some(
            (r) => r.path === `/app/api/farms/farm-1/fields/${fieldId}/entries`,
          ),
      ).toBe(true),
    );
  });
});
