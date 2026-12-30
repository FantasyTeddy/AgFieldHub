import { notifications } from "@mantine/notifications";
import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Link } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "../App.tsx";
import type { InvitedToFarm } from "../api/admin.ts";
import type { AccountInfo } from "../api/client.ts";
import type { Farm } from "../api/farms.ts";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

vi.mock("../components/FieldMap.tsx", () => ({ FieldMap: () => null }));

beforeEach(() => notifications.clean());

const miller: Farm = { id: "farm-m", name: "Miller Farm", role: "Member" };
const own: Farm = { id: "farm-1", name: "Novak", role: "Owner" };
const password = "a long and uncommon password";

/** A server with an invitation to a farm, which works once. */
function server({
  account = null,
  farms = [own],
  invited = {},
  acceptProblem,
  joinedMeanwhile = false,
}: {
  account?: AccountInfo | null;
  farms?: Farm[];
  invited?: Partial<InvitedToFarm>;
  /** The account joins in another tab while the page is open. */
  joinedMeanwhile?: boolean;
  acceptProblem?: { status: number; body: object };
} = {}) {
  let used = false;
  let elsewhere = false;
  const inFarms = account ? farms : [];
  const invalid = { status: 400, body: { code: "InvalidLink" } };
  return fakeServer(
    ({ method, path }) => {
      switch (path) {
        case "/app/api/invitation/lookup":
          return used
            ? invalid
            : {
                body: {
                  email: "jan@example.com",
                  expiresAt: "2027-01-06T14:20:00Z",
                  farm: {
                    name: "Miller Farm",
                    role: "Member",
                    inviterName: "Thomas Miller",
                    newAccounts: true,
                    alreadyMember: false,
                    ...invited,
                    ...(elsewhere && { alreadyMember: true }),
                  },
                },
              };
        case "/app/api/invitation/accept":
          if (acceptProblem) {
            return acceptProblem;
          }
          used = true;
          account = { ...testAccount, email: "jan@example.com" };
          inFarms.push(miller);
          return { body: { account, setupRequired: false } };
        case "/app/api/invitation/join":
          if (joinedMeanwhile) {
            elsewhere = true;
            return { status: 409, body: { code: "AlreadyMember" } };
          }
          if (used) {
            return invalid;
          }
          used = true;
          inFarms.push(miller);
          return { body: miller };
        case "/app/api/session":
          if (method === "POST") {
            account = testAccount;
            inFarms.push(...farms);
          } else if (method === "DELETE") {
            account = null;
            return { status: 204 };
          }
          return { body: { account, setupRequired: false } };
        case "/app/api/account/name":
          account = testAccount;
          return { body: account };
        default:
          return path.endsWith("/dashboard")
            ? { body: { ...emptyDashboard, fieldCount: 1 } }
            : path.endsWith("/fields")
              ? { body: [] }
              : undefined;
      }
    },
    { farms: inFarms },
  );
}

const open = () => renderAt("/invitation#token=abc", <App />);
const joinTitle = () =>
  screen.findByRole("heading", { level: 1, name: "Join Miller Farm" });

describe("joining a farm (FRM-03)", () => {
  it("creates an account and opens the farm", async () => {
    const requests = server();
    open();
    await joinTitle();
    expect(
      screen.getByText(/^Thomas Miller invites you as a member\./),
    ).toBeInTheDocument();
    expect(screen.getByText("jan@example.com")).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText(/Your name/), "Jan Novak");
    await userEvent.type(screen.getByLabelText(/^Password/), password);
    await userEvent.click(
      screen.getByRole("button", { name: "Create account and join" }),
    );

    expect(
      await screen.findByText("You are now a member of Miller Farm."),
    ).toBeInTheDocument();
    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Nothing needs your attention",
      }),
    ).toBeInTheDocument();
    expect(
      requests.find(({ path }) => path === "/app/api/invitation/accept")?.body,
    ).toEqual({ token: "abc", name: "Jan Novak", password });
    // The used link is not asked about again: it would seem broken for a moment.
    expect(
      requests.filter(({ path }) => path === "/app/api/invitation/lookup"),
    ).toHaveLength(1);
  });

  it("says that the address has an account only after trying, with the way to log in", async () => {
    server({ acceptProblem: { status: 409, body: { code: "EmailTaken" } } });
    open();
    await joinTitle();
    expect(screen.queryByText(/already an account/)).toBeNull();
    await userEvent.click(
      screen.getByRole("button", { name: "Create account and join" }),
    );
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "There is already an account with this address. Log in to join with it.",
    );
    await userEvent.click(
      screen.getByRole("link", { name: "Already have an account? Log in" }),
    );
    expect(
      await screen.findByRole("heading", { level: 1, name: "Log in" }),
    ).toBeInTheDocument();
  });

  it("joins after logging in, with an account of another address", async () => {
    const requests = server();
    open();
    await userEvent.click(
      await screen.findByRole("link", {
        name: "Already have an account? Log in",
      }),
    );
    await userEvent.type(
      await screen.findByLabelText(/^Email address/),
      testAccount.email,
    );
    await userEvent.type(screen.getByLabelText(/^Password/), password);
    await userEvent.click(screen.getByRole("button", { name: "Log in" }));

    await joinTitle();
    await waitFor(() => expect(screen.getByRole("heading")).toHaveFocus());
    expect(screen.getByText(testAccount.name ?? "")).toBeInTheDocument();
    expect(screen.getByText(testAccount.email)).toBeInTheDocument();
    expect(
      screen.getByText("The invitation was made for jan@example.com."),
    ).toBeInTheDocument();
    expect(
      await screen.findByText("Your farm “Novak” stays as it is."),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Join farm" }));

    expect(
      await screen.findByText("You are now a member of Miller Farm."),
    ).toBeInTheDocument();
    await screen.findByRole("heading", {
      level: 1,
      name: "Nothing needs your attention",
    });
    // The farm that was joined is open, not the one from before.
    await waitFor(() =>
      expect(
        requests.some(({ path }) => path === "/app/api/farms/farm-m/dashboard"),
      ).toBe(true),
    );
    expect(
      requests.some(({ path }) => path === "/app/api/farms/farm-1/dashboard"),
    ).toBe(false);
  });

  it("does not mention the address when it is that of the account", async () => {
    server({ account: { ...testAccount, email: "Jan@Example.com" } });
    open();
    await screen.findByRole("button", { name: "Join farm" });
    expect(screen.queryByText(/The invitation was made for/)).toBeNull();
  });

  it("logs out for another account", async () => {
    server({ account: testAccount });
    open();
    await userEvent.click(
      await screen.findByRole("button", { name: "Use another account" }),
    );
    expect(
      await screen.findByRole("button", { name: "Create account and join" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("heading")).toHaveFocus();
  });

  it("only offers the login when new accounts are not possible", async () => {
    server({ invited: { newAccounts: false } });
    open();
    await joinTitle();
    expect(
      screen.getByText(/^You need an account on this server to join\./),
    ).toBeInTheDocument();
    expect(screen.queryByLabelText(/^Password/)).toBeNull();
    await userEvent.click(screen.getByRole("link", { name: "Log in" }));
    expect(await screen.findByLabelText(/^Password/)).toBeInTheDocument();
  });

  it("tells a member that there is nothing to join", async () => {
    server({ account: testAccount, invited: { alreadyMember: true } });
    open();
    expect(
      await screen.findByText("You are already a member of this farm."),
    ).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Join farm" })).toBeNull();
    await userEvent.click(
      screen.getByRole("link", { name: "Open AgFieldHub" }),
    );
    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Nothing needs your attention",
      }),
    ).toBeInTheDocument();
  });

  it("says so when the account has joined in another tab meanwhile", async () => {
    server({ account: testAccount, joinedMeanwhile: true });
    open();
    await userEvent.click(
      await screen.findByRole("button", { name: "Join farm" }),
    );
    expect(
      await screen.findByText("You are already a member of this farm."),
    ).toBeInTheDocument();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("starts over with another link in the same tab", async () => {
    server({ acceptProblem: { status: 409, body: { code: "EmailTaken" } } });
    renderAt(
      "/invitation#token=abc",
      <>
        <App />
        <Link to="/invitation#token=def">Second link</Link>
      </>,
    );
    await joinTitle();
    await userEvent.type(screen.getByLabelText(/Your name/), "Jan");
    await userEvent.click(
      screen.getByRole("button", { name: "Create account and join" }),
    );
    await screen.findByRole("alert");
    await userEvent.click(screen.getByRole("link", { name: "Second link" }));
    await joinTitle();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByLabelText(/Your name/)).toHaveValue("");
  });

  it("asks an account without a name for it first (FRM-07)", async () => {
    server({ account: { ...testAccount, name: null } });
    open();
    await userEvent.type(await screen.findByLabelText(/Your name/), "Jan");
    await userEvent.click(screen.getByRole("button", { name: "Continue" }));
    expect(
      await screen.findByRole("button", { name: "Join farm" }),
    ).toBeInTheDocument();
  });

  it.each([
    [{ role: "Owner" }, /^Thomas Miller invites you as an owner\./],
    [{ role: "Owner", inviterName: null }, /^You are invited as an owner\./],
    [{ inviterName: null }, /^You are invited as a member\./],
  ] as const)("says as what someone joins: %o", async (invited, text) => {
    server({ invited });
    open();
    expect(await screen.findByText(text)).toBeInTheDocument();
  });

  it("uses the language of the account", async () => {
    server({ account: { ...testAccount, language: "de" } });
    open();
    expect(
      await screen.findByRole("button", { name: "Betrieb beitreten" }),
    ).toBeInTheDocument();
  });
});
