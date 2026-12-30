import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import { fakeServer, renderAt, testAccount } from "../test/render.tsx";

describe("settings", () => {
  it("keeps a language the user has not chosen unchosen when other settings change (LANG-01)", async () => {
    const account = { ...testAccount, language: null };
    const requests = fakeServer((request) =>
      request.method === "PUT"
        ? {
            body: {
              ...account,
              unitSystem: "Imperial",
            },
          }
        : { body: { account } },
    );
    renderAt("/settings", <App />);

    await userEvent.click(await screen.findByLabelText(/Imperial/));

    await waitFor(() =>
      expect(requests.find((r) => r.method === "PUT")?.body).toEqual({
        language: null,
        unitSystem: "Imperial",
        colorScheme: "Auto",
      }),
    );
  });

  it.each([
    ["WrongPassword", 400, "Current password", /current password is wrong/],
    ["EmailTaken", 409, "New email address", /already uses this email/],
  ])(
    "says a problem with an input at the input (%s)",
    async (code, status, label, text) => {
      fakeServer((request) =>
        request.method === "PUT"
          ? { status, body: { code } }
          : { body: { account: testAccount } },
      );
      renderAt("/settings", <App />);
      const form = within(
        await screen.findByRole("group", { name: "Email address" }),
      );
      await userEvent.type(
        form.getByLabelText(/New email address/),
        "new@example.com",
      );
      await userEvent.type(form.getByLabelText(/Current password/), "wrong");
      await userEvent.click(form.getByRole("button", { name: /Change/ }));

      const input = form.getByLabelText(new RegExp(label));
      await waitFor(() => expect(input).toHaveAccessibleDescription(text));
      expect(input).toBeInvalid();
      // Once, and not at the other input.
      expect(form.getAllByRole("alert")).toHaveLength(1);
    },
  );

  it("says a problem without an input of its own above the form", async () => {
    fakeServer((request) =>
      request.method === "PUT"
        ? {
            status: 429,
            body: { code: "TooManyAttempts", retryAfterSeconds: 20 },
          }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);
    const form = within(
      await screen.findByRole("group", { name: "Email address" }),
    );
    await userEvent.type(form.getByLabelText(/New email address/), "n@e.com");
    await userEvent.type(form.getByLabelText(/Current password/), "wrong");
    await userEvent.click(form.getByRole("button", { name: /Change/ }));
    expect(await form.findByRole("alert")).toHaveTextContent(/20 seconds/);
    expect(form.getByLabelText(/Current password/)).toBeValid();
  });

  it("logs out from the account menu on every page", async () => {
    let account: typeof testAccount | null = testAccount;
    const requests = fakeServer((request) => {
      if (request.method === "DELETE") {
        account = null;
        return { status: 204 };
      }
      if (request.path === "/app/api/farms/farm-1/devices") {
        return { body: [] };
      }
      return { body: { account } };
    });
    renderAt("/farms/farm-1/devices", <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Account: Alex Farmer",
      }),
    );
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Log out" }),
    );

    expect(
      await screen.findByRole("heading", { name: "Log in" }),
    ).toBeInTheDocument();
    expect(requests.some((r) => r.method === "DELETE")).toBe(true);
  });

  it("stays logged in and shows the problem when logging out fails", async () => {
    fakeServer((request) =>
      request.method === "DELETE"
        ? { status: 500 }
        : { body: { account: testAccount } },
    );
    renderAt("/", <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Account: Alex Farmer",
      }),
    );
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Log out" }),
    );

    expect(
      await screen.findByText(/Something went wrong\./),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Overview" })).toBeInTheDocument();
  });

  it("changes the email address after the current password, and shows the new one (UI-09)", async () => {
    const requests = fakeServer((request) =>
      request.method === "PUT" && request.path === "/app/api/account/email"
        ? {
            body: {
              account: { ...testAccount, email: "new@example.com" },
              confirmationSent: false,
            },
          }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);

    await userEvent.type(
      await screen.findByRole("textbox", { name: /New email address/ }),
      "new@example.com",
    );
    await userEvent.type(
      screen.getAllByLabelText(/Current password/)[0],
      "the current password",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Change email address" }),
    );

    expect(
      await screen.findByText(/Email address changed\./),
    ).toBeInTheDocument();
    expect(
      screen.getByText(
        "Current address: new@example.com. You use it to log in.",
      ),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "PUT")?.body).toEqual({
      email: "new@example.com",
      currentPassword: "the current password",
    });
  });

  it("says that a link must be opened first, and keeps showing the present address (UI-09)", async () => {
    fakeServer((request) =>
      request.method === "PUT"
        ? { body: { account: testAccount, confirmationSent: true } }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);

    await userEvent.type(
      await screen.findByRole("textbox", { name: /New email address/ }),
      "new@example.com",
    );
    await userEvent.type(
      screen.getAllByLabelText(/Current password/)[0],
      "the current password",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Change email address" }),
    );

    expect(
      await screen.findByText(/A link was sent to new@example\.com\./),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Email address changed/)).not.toBeInTheDocument();
    expect(
      screen.getByText(/Current address: farmer@example\.com\./),
    ).toBeInTheDocument();
  });

  it("changes the password and says that other sessions ended (UI-09, ADR-0018)", async () => {
    const requests = fakeServer((request) =>
      request.method === "PUT"
        ? { status: 204 }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);

    const current = (await screen.findAllByLabelText(/Current password/))[1];
    await userEvent.type(current, "the current password");
    await userEvent.type(
      screen.getByLabelText(/^New password/),
      "a new and long password",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Change password" }),
    );

    const saved =
      "Password changed. You were logged out in all other browsers.";
    expect(await screen.findByText(saved)).toBeInTheDocument();
    expect(current).toHaveValue("");
    expect(requests.find((r) => r.method === "PUT")?.body).toEqual({
      currentPassword: "the current password",
      newPassword: "a new and long password",
    });

    // The message is about the last change; it goes once the user enters something new.
    await userEvent.type(current, "x");
    expect(screen.queryByText(saved)).not.toBeInTheDocument();
  });

  it("explains why a password was refused, without logging out", async () => {
    fakeServer((request) =>
      request.method === "PUT"
        ? { status: 400, body: { code: "PasswordTooCommon" } }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);

    await userEvent.type(
      (await screen.findAllByLabelText(/Current password/))[1],
      "the current password",
    );
    await userEvent.type(
      screen.getByLabelText(/^New password/),
      "passwordpassword",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Change password" }),
    );

    expect(
      await screen.findByText(/This password is too common/),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 1, name: "Settings" }),
    ).toBeInTheDocument();
  });
});
