import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

const admin = { ...testAccount, isAdmin: true };

const configured = {
  host: "smtp.example.com",
  port: 587,
  security: "StartTls",
  user: "hub",
  passwordSet: true,
  senderAddress: "hub@example.com",
  senderName: null,
};

function server(
  email: object | null,
  test: { status: number; body?: unknown } = { status: 204 },
) {
  return fakeServer((request) => {
    if (request.path === "/app/api/admin/settings") {
      return {
        body: {
          registrationOpen: false,
          emailConfigured: email !== null,
          email,
        },
      };
    }
    if (request.path === "/app/api/admin/settings/email/test") {
      return test;
    }
    if (request.path === "/app/api/admin/settings/email") {
      return { status: 204 };
    }
    if (request.path === "/app/api/admin/users") {
      return { body: { users: [], page: 1, pageSize: 25, total: 0 } };
    }
    if (request.path === "/app/api/admin/invitations") {
      return { body: [] };
    }
    return serverTabAnswer(request) ?? { body: { account: admin } };
  });
}

async function openServerTab() {
  renderAt("/admin", <App />);
  await userEvent.click(await screen.findByRole("tab", { name: "Server" }));
}

describe("email settings (ACC-05)", () => {
  it("sets up email with the entered server and sender", async () => {
    const requests = server(null);
    await openServerTab();

    await userEvent.click(
      await screen.findByRole("button", { name: "Set up" }),
    );
    // One help line for server and port, read with either input.
    const help =
      "As given by your email provider, for example smtp.example.com with port 587.";
    expect(
      screen.getByRole("textbox", { name: /SMTP server/ }),
    ).toHaveAccessibleDescription(help);
    expect(
      screen.getByRole("textbox", { name: /Port/ }),
    ).toHaveAccessibleDescription(help);
    await userEvent.type(
      screen.getByRole("textbox", { name: /SMTP server/ }),
      "smtp.example.com",
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: /User name/ }),
      "hub",
    );
    await userEvent.type(screen.getByLabelText(/^Password/), "secret");
    await userEvent.type(
      screen.getByRole("textbox", { name: /Sender address/ }),
      "hub@example.com",
    );
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(await screen.findByRole("button", { name: "Set up" })).toHaveFocus();
    expect(
      requests.find(
        (request) =>
          request.method === "PUT" &&
          request.path === "/app/api/admin/settings/email",
      )?.body,
    ).toEqual({
      host: "smtp.example.com",
      port: 587,
      security: "StartTls",
      user: "hub",
      password: "secret",
      senderAddress: "hub@example.com",
      senderName: "",
    });
  });

  it("keeps the saved password when its field is left empty", async () => {
    const requests = server(configured);
    await openServerTab();

    await userEvent.click(
      await screen.findByRole("button", { name: "Change" }),
    );
    expect(screen.getByRole("textbox", { name: /SMTP server/ })).toHaveFocus();
    expect(
      screen.getByText("Leave empty to keep the saved password."),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await screen.findByRole("button", { name: "Change" });
    const put = requests.find(
      (request) =>
        request.method === "PUT" &&
        request.path === "/app/api/admin/settings/email",
    );
    expect(put?.body).toMatchObject({
      host: "smtp.example.com",
      password: null,
    });
  });

  it("sends a test email and says so", async () => {
    server(configured);
    await openServerTab();

    expect(
      await screen.findByText(
        "Emails come from hub@example.com through smtp.example.com.",
      ),
    ).toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Send test email" }),
    );

    expect(
      await screen.findByText(
        "Test email sent to farmer@example.com. Check that it arrived.",
      ),
    ).toBeInTheDocument();
  });

  it("shows the mail server's reason when sending fails", async () => {
    server(configured, {
      status: 502,
      body: { code: "EmailFailed", detail: "550 Mailbox unknown" },
    });
    await openServerTab();

    await userEvent.click(
      await screen.findByRole("button", { name: "Send test email" }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The email could not be sent: 550 Mailbox unknown",
    );
  });
});
