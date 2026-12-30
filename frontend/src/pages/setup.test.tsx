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
    let session: object = notSetUp;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/setup") {
        session = {
          account: { ...testAccount, isAdmin: true },
          setupRequired: false,
        };
        return { body: session };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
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
    await userEvent.type(screen.getByLabelText(/Your name/), "Ann Admin");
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
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    const setup = requests.find((request) => request.path === "/app/api/setup");
    expect(setup?.body).toEqual({
      name: "Ann Admin",
      email: "admin@example.com",
      password: "a long and uncommon password",
      code: "K7QM-3XWD-9PHT-R2NC",
    });
  });

  it("says when the code is wrong", async () => {
    fakeServer((request) =>
      request.method === "POST"
        ? { status: 400, body: { code: "WrongSetupCode" } }
        : { body: notSetUp },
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
