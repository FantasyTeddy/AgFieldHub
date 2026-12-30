import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useEffect } from "react";
import { useNavigate, type NavigateFunction } from "react-router";
import { describe, expect, it, vi } from "vitest";
import { App } from "../App.tsx";
import {
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
  type FakeResponse,
  type ReceivedRequest,
} from "../test/render.tsx";

const ben = {
  id: "0195a1b2-0000-7000-8000-000000000002",
  email: "ben@example.com",
  isAdmin: false,
  disabledAt: null,
  createdAt: "2026-04-02T10:00:00Z",
  devices: 2,
  fields: 14,
  isYou: false,
  confirmationPending: false,
};

function server(
  answer: (request: ReceivedRequest) => FakeResponse | undefined = () =>
    undefined,
) {
  return fakeServer((request) => {
    switch (request.path) {
      case "/app/api/farms/farm-1/devices":
        return { body: [] };
      case "/app/api/admin/users":
        return { body: { users: [ben], page: 1, pageSize: 25, total: 1 } };
      case `/app/api/admin/users/${ben.id}`:
        return { body: ben };
      case "/app/api/admin/invitations":
        return { body: [] };
      default:
        return (
          answer(request) ??
          serverTabAnswer(request) ?? {
            body: { account: { ...testAccount, isAdmin: true } },
          }
        );
    }
  });
}

/** Stands in for the back button of the browser. */
let navigate: NavigateFunction;
function BackButton() {
  const go = useNavigate();
  useEffect(() => {
    navigate = go;
  }, [go]);
  return null;
}
const goBack = () => act(async () => navigate(-1));

const show = (path: string) =>
  renderAt(
    path,
    <>
      <App />
      <BackButton />
    </>,
  );

async function openFromMenu(name: string) {
  await userEvent.click(await screen.findByRole("button", { name: /Account/ }));
  await userEvent.click(await screen.findByRole("menuitem", { name }));
  return screen.findByRole("dialog", { name });
}

const page = () => screen.getByRole("heading", { level: 1, name: "Devices" });

describe("windows over the page (UI-01)", () => {
  it("leaves the page in place, and gives it the title and the focus back", async () => {
    server();
    show("/farms/farm-1/devices");
    const heading = await screen.findByRole("heading", {
      level: 1,
      name: "Devices",
    });

    const settings = await openFromMenu("Settings");
    expect(page()).toBe(heading);
    expect(heading.closest("[inert]")).not.toBeNull();
    expect(settings.closest("[inert]")).toBeNull();
    expect(document.title).toBe("Settings – AgFieldHub");
    expect(settings.contains(document.activeElement)).toBe(true);

    await userEvent.click(
      within(settings).getByRole("button", { name: "Close" }),
    );
    await waitFor(() => expect(settings).not.toBeInTheDocument());
    expect(page()).toBe(heading);
    expect(heading.closest("[inert]")).toBeNull();
    expect(document.title).toBe("Devices – AgFieldHub");
    expect(screen.getByRole("button", { name: /Account/ })).toHaveFocus();
  });

  it("closes to the page it came from, however far one went in it, and the back button does not open it again", async () => {
    server();
    show("/");
    await userEvent.click(await screen.findByRole("link", { name: "Devices" }));
    const administration = await openFromMenu("Administration");
    await userEvent.click(await screen.findByRole("tab", { name: "Backups" }));
    await userEvent.click(screen.getByRole("tab", { name: "Users" }));
    await userEvent.click(
      await screen.findByRole("link", { name: "Manage: ben@example.com" }),
    );
    await screen.findByRole("heading", { level: 2, name: ben.email });

    await userEvent.click(screen.getByRole("button", { name: "Close" }));
    await waitFor(() => expect(administration).not.toBeInTheDocument());
    expect(page()).toBeInTheDocument();

    await goBack();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Overview" })).toHaveAttribute(
      "aria-current",
      "page",
    );
  });

  it("goes back inside the window first, and then closes it", async () => {
    server();
    show("/farms/farm-1/devices");
    await openFromMenu("Administration");
    await userEvent.click(
      await screen.findByRole("link", { name: "Manage: ben@example.com" }),
    );
    await screen.findByRole("heading", { level: 2, name: ben.email });

    await goBack();
    expect(
      await screen.findByRole("list", { name: "Users" }),
    ).toBeInTheDocument();
    await goBack();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(page()).toBeInTheDocument();
  });

  it("opened directly, closes to the overview", async () => {
    server();
    show("/settings");
    const settings = await screen.findByRole("dialog", { name: "Settings" });

    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(settings).not.toBeInTheDocument());
    expect(screen.getByRole("link", { name: "Overview" })).toHaveAttribute(
      "aria-current",
      "page",
    );
  });

  it("goes back once when Close is clicked twice", async () => {
    server();
    show("/farms/farm-1/fields");
    await screen.findByRole("heading", { level: 1, name: "Fields" });
    await userEvent.click(screen.getByRole("link", { name: "Devices" }));
    await screen.findByRole("heading", { level: 1, name: "Devices" });
    const settings = await openFromMenu("Settings");
    const close = within(settings).getByRole("button", { name: "Close" });
    act(() => {
      close.click();
      close.click();
    });
    await waitFor(() => expect(settings).not.toBeInTheDocument());
    expect(page()).toBeInTheDocument();

    // It can be opened and closed again.
    const again = await openFromMenu("Settings");
    await userEvent.click(within(again).getByRole("button", { name: "Close" }));
    await waitFor(() => expect(again).not.toBeInTheDocument());
    expect(page()).toBeInTheDocument();
  });

  it("after reloading, closes to the page that was behind it", async () => {
    server();
    const before = show("/farms/farm-1/devices");
    await openFromMenu("Settings");
    before.unmount();
    const entry = {
      type: "reload",
      name: "",
      entryType: "navigation",
      startTime: 0,
      duration: 0,
      toJSON: () => null,
    };
    const reloaded = vi
      .spyOn(performance, "getEntriesByType")
      .mockReturnValue([entry]);

    show("/settings");
    const settings = await screen.findByRole("dialog", { name: "Settings" });
    await userEvent.click(
      within(settings).getByRole("button", { name: "Close" }),
    );
    await waitFor(() => expect(settings).not.toBeInTheDocument());
    expect(page()).toBeInTheDocument();
    reloaded.mockRestore();
  });

  it("does not lose the input of a form to Escape, but closes with its button", async () => {
    server();
    show("/farms/farm-1/devices");
    const settings = await openFromMenu("Settings");
    const email = within(settings).getByLabelText(/New email address/);
    await userEvent.type(email, "new@example.com");
    await userEvent.keyboard("{Escape}");
    expect(email).toHaveValue("new@example.com");

    // Without input there is nothing to lose.
    await userEvent.clear(email);
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(settings).not.toBeInTheDocument());
  });

  it("gives way to the login when the session ends, also over a page without login", async () => {
    let account: typeof testAccount | null = testAccount;
    fakeServer((request) =>
      account === null && request.path !== "/app/api/session"
        ? { status: 401 }
        : { body: { account, texts: {}, serverLanguage: "en" } },
    );
    show("/privacy");
    await screen.findByRole("heading", { level: 1, name: "Privacy policy" });
    const settings = await openFromMenu("Settings");
    account = null;
    await userEvent.click(within(settings).getByLabelText("Imperial"));
    expect(
      await screen.findByRole("heading", { name: "Log in" }),
    ).toBeInTheDocument();
  });

  it("shows no administration to someone who is not an admin", async () => {
    const requests = fakeServer(() => ({ body: { account: testAccount } }));
    show("/admin");
    expect(
      await screen.findByRole("dialog", { name: "Page not found" }),
    ).toBeInTheDocument();
    expect(requests.some((r) => r.path.includes("/admin/"))).toBe(false);
  });

  it("says itself that the server cannot be reached, as what is behind it cannot be used", async () => {
    server();
    show("/farms/farm-1/devices");
    const settings = await openFromMenu("Settings");
    vi.stubGlobal("fetch", async () => {
      throw new TypeError("Failed to fetch");
    });
    window.dispatchEvent(new Event("visibilitychange"));
    expect(
      await within(settings).findByText(
        "The server cannot be reached.",
        {},
        { timeout: 4000 },
      ),
    ).toBeInTheDocument();
    expect(screen.getAllByText("The server cannot be reached.")).toHaveLength(
      1,
    );
  });

  it("stays open when Escape closes a question on top of it", async () => {
    server();
    show(`/admin/users/${ben.id}`);
    await userEvent.click(
      await screen.findByRole("button", { name: "Disable" }),
    );
    const question = await screen.findByRole("dialog", {
      name: /^Disable ben/,
    });

    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(question).not.toBeInTheDocument());
    expect(
      screen.getByRole("dialog", { name: "Administration" }),
    ).toBeInTheDocument();

    await userEvent.keyboard("{Escape}");
    await waitFor(() =>
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument(),
    );
  });

  it("keeps the search of the users while one of them is open, and the focus in the window", async () => {
    server();
    show("/admin");
    await userEvent.type(
      await screen.findByRole("searchbox", {
        name: "Search by name or email address",
      }),
      "ben",
    );
    await userEvent.click(
      await screen.findByRole("link", { name: "Manage: ben@example.com" }),
    );
    await screen.findByRole("heading", { level: 2, name: ben.email });
    expect(screen.getByRole("dialog").contains(document.activeElement)).toBe(
      true,
    );

    await userEvent.click(screen.getByRole("link", { name: "All users" }));
    expect(
      await screen.findByRole("searchbox", {
        name: "Search by name or email address",
      }),
    ).toHaveValue("ben");
  });

  it("can be used when the page behind it cannot be loaded", async () => {
    server(({ path }) =>
      path === "/app/api/farms/farm-1/dashboard" ? { status: 500 } : undefined,
    );
    show("/settings");

    expect(await screen.findByRole("alert")).toBeInTheDocument();
    expect(
      within(screen.getByRole("dialog", { name: "Settings" })).getByRole(
        "button",
        { name: "Change password" },
      ),
    ).toBeInTheDocument();
  });

  it("says so when an account does not exist, and leads on to the others", async () => {
    server(({ path }) => (path.endsWith("dead") ? { status: 404 } : undefined));
    show("/admin/users/0195a1b2-0000-7000-8000-00000000dead");
    expect(
      await screen.findByRole("heading", { name: "Account not found" }),
    ).toBeInTheDocument();

    await userEvent.click(screen.getByRole("tab", { name: "Users" }));
    expect(
      await screen.findByRole("list", { name: "Users" }),
    ).toBeInTheDocument();
  });
});
