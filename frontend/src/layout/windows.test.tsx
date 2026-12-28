import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useEffect } from "react";
import { useNavigate, type NavigateFunction } from "react-router";
import { describe, expect, it } from "vitest";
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
      case "/app/api/devices":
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
    show("/devices");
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
    show("/devices");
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
      await screen.findByRole("searchbox", { name: "Search by email address" }),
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
      await screen.findByRole("searchbox", { name: "Search by email address" }),
    ).toHaveValue("ben");
  });

  it("can be used when the page behind it cannot be loaded", async () => {
    server(({ path }) =>
      path === "/app/api/dashboard" ? { status: 500 } : undefined,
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
