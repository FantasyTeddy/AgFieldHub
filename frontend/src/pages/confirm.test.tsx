import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const userId = "0195a1b2-0000-7000-8000-000000000003";

async function confirmWith(password: string) {
  await userEvent.type(await screen.findByLabelText(/^Password/), password);
  await userEvent.click(
    screen.getByRole("button", { name: "Confirm and log in" }),
  );
}

describe("confirming a signed-up address (ACC-02)", () => {
  it("confirms with the account and token after # and the password chosen at sign-up, and opens the dashboard", async () => {
    let account: typeof testAccount | null = null;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/registration/confirm") {
        account = testAccount;
        return { body: { account } };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt(`/confirm-email#user=${userId}&token=abc-123`, <App />);

    expect(
      await screen.findByText(
        "Enter the password you chose when you created the account.",
      ),
    ).toBeInTheDocument();
    // Nothing is confirmed before the password is entered.
    expect(
      requests.some(
        (request) => request.path === "/app/api/registration/confirm",
      ),
    ).toBe(false);

    await confirmWith("the password of the new farmer");

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    const confirms = requests.filter(
      (request) => request.path === "/app/api/registration/confirm",
    );
    expect(confirms).toHaveLength(1);
    expect(confirms[0].body).toEqual({
      userId,
      token: "abc-123",
      password: "the password of the new farmer",
    });
  });

  it("explains a wrong password, and how the owner of the address takes it over", async () => {
    fakeServer((request) =>
      request.path === "/app/api/registration/confirm"
        ? { status: 400, body: { code: "WrongPassword" } }
        : { body: { account: null } },
    );
    renderAt(`/confirm-email#user=${userId}&token=abc-123`, <App />);

    await confirmWith("someone else's password");

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This is not the password chosen when the account was created. If you did not create it yourself, use “Forgot your password?” on the login page to set your own.",
    );
  });

  it("says when the link does not work", async () => {
    fakeServer((request) =>
      request.path === "/app/api/registration/confirm"
        ? { status: 400, body: { code: "InvalidLink" } }
        : { body: { account: null } },
    );
    renderAt(`/confirm-email#user=${userId}&token=used`, <App />);

    await confirmWith("the password of the new farmer");

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This link has expired or was already used.",
    );
    expect(
      screen.getByRole("link", { name: "Go to the login page" }),
    ).toHaveAttribute("href", "/");
  });

  it("says so for a link without its token, without asking the server", async () => {
    const requests = fakeServer(() => ({ body: { account: null } }));
    renderAt("/confirm-email", <App />);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This link has expired or was already used.",
    );
    expect(
      requests.some(
        (request) => request.path === "/app/api/registration/confirm",
      ),
    ).toBe(false);
  });
});

describe("confirming a new address of an account (UI-09)", () => {
  const path = "/app/api/email-change/confirm";
  const link = `/confirm-email#user=${userId}&email=new%2Baddress%40example.com&token=abc-123`;

  it("names the new address, and changes it with the password", async () => {
    let account: typeof testAccount | null = null;
    const requests = fakeServer((request) => {
      if (request.path === path) {
        account = { ...testAccount, email: "new+address@example.com" };
        return { body: { account } };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt(link, <App />);

    expect(
      await screen.findByRole("heading", {
        name: "Confirm your new email address",
      }),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/then changes to new\+address@example\.com\./),
    ).toBeInTheDocument();
    await confirmWith("the password of the account");

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    expect(requests.find((request) => request.path === path)?.body).toEqual({
      userId,
      email: "new+address@example.com",
      token: "abc-123",
      password: "the password of the account",
    });
  });

  it("says that the password is not the one of the account", async () => {
    fakeServer((request) =>
      request.path === path
        ? { status: 400, body: { code: "WrongPassword" } }
        : { body: { account: null } },
    );
    renderAt(link, <App />);

    await confirmWith("the password of a stranger");

    expect(
      await screen.findByText("This is not the password of the account."),
    ).toBeInTheDocument();
  });
});
