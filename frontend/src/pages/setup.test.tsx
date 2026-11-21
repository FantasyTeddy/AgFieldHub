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

const notSetUp = { account: null, setupRequired: true };

describe("first start (ACC-01)", () => {
  it("asks for the admin account and the set-up code instead of a login, and then shows the dashboard", async () => {
    let session: object = { ...notSetUp, setupCodeRequired: true };
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/setup") {
        session = {
          account: { ...testAccount, isAdmin: true },
          setupRequired: false,
          setupCodeRequired: false,
        };
        return { body: session };
      }
      if (request.path === "/app/api/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: session };
    });
    renderAt("/", <App />);

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Set up AgFieldHub",
      }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Log in" }),
    ).not.toBeInTheDocument();
    await userEvent.type(
      screen.getByLabelText(/Email address/),
      "admin@example.com",
    );
    await userEvent.type(
      screen.getByLabelText(/^Password/),
      "a long and uncommon password",
    );
    await userEvent.type(
      screen.getByLabelText(/Set-up code/),
      "K7QM-3XWD-9PHT-R2NC",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Create admin account" }),
    );

    expect(
      await screen.findByRole("heading", { level: 1, name: "Dashboard" }),
    ).toBeInTheDocument();
    const setup = requests.find((request) => request.path === "/app/api/setup");
    expect(setup?.body).toEqual({
      email: "admin@example.com",
      password: "a long and uncommon password",
      code: "K7QM-3XWD-9PHT-R2NC",
    });
  });

  it("does not ask for the code on the server itself", async () => {
    fakeServer(() => ({ body: { ...notSetUp, setupCodeRequired: false } }));
    renderAt("/", <App />);

    expect(
      await screen.findByRole("button", { name: "Create admin account" }),
    ).toBeInTheDocument();
    expect(screen.queryByLabelText(/Set-up code/)).not.toBeInTheDocument();
  });

  it("says when the code is wrong", async () => {
    fakeServer((request) =>
      request.method === "POST"
        ? { status: 400, body: { code: "WrongSetupCode" } }
        : { body: { ...notSetUp, setupCodeRequired: true } },
    );
    renderAt("/", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      "admin@example.com",
    );
    await userEvent.type(
      screen.getByLabelText(/^Password/),
      "a long and uncommon password",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Create admin account" }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The set-up code is missing or wrong.",
    );
  });
});
