import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

function server(
  answer: (address: unknown) => { status: number; body?: object },
) {
  let stored = "http://192.168.1.20:5000";
  return fakeServer((request) => {
    if (request.path === "/app/api/admin/settings/server-address") {
      const response = answer(request.body);
      const body = request.body;
      if (
        response.status === 204 &&
        typeof body === "object" &&
        body !== null &&
        "address" in body &&
        typeof body.address === "string"
      ) {
        stored = body.address;
      }
      return response;
    }
    if (request.path === "/app/api/admin/settings") {
      return {
        body: {
          registrationOpen: false,
          emailConfigured: false,
          email: null,
          serverAddress: stored,
          logRetentionDays: 7,
        },
      };
    }
    if (request.path === "/app/api/admin/backups") {
      return { body: { problem: "None" } };
    }
    return (
      serverTabAnswer(request) ?? {
        body: { account: { ...testAccount, isAdmin: true } },
      }
    );
  });
}

describe("the server address (ACC-05)", () => {
  it("is shown on the Server tab and saved by the admin", async () => {
    const requests = server(() => ({ status: 204 }));
    renderAt("/admin?tab=server", <App />);

    const input = await screen.findByRole("textbox", { name: "Address" });
    expect(input).toHaveValue("http://192.168.1.20:5000");
    expect(screen.getByRole("button", { name: "Save address" })).toBeDisabled();

    await userEvent.clear(input);
    await userEvent.type(input, "https://hub.example.com");
    await userEvent.click(screen.getByRole("button", { name: "Save address" }));

    expect(await screen.findByText("Saved.")).toBeInTheDocument();
    expect(
      requests.find(
        (request) => request.path === "/app/api/admin/settings/server-address",
      )?.body,
    ).toEqual({ address: "https://hub.example.com" });
  });

  it("closes with Escape once the input is saved, but not when saving failed", async () => {
    let status = 400;
    server(() =>
      status === 204
        ? { status }
        : { status, body: { code: "InvalidServerAddress" } },
    );
    renderAt("/admin?tab=server", <App />);
    const input = await screen.findByRole("textbox", { name: "Address" });
    await userEvent.clear(input);
    await userEvent.type(input, "https://hub.example.com");
    const save = screen.getByRole("button", { name: "Save address" });

    await userEvent.click(save);
    await waitFor(() => expect(input).toBeInvalid());
    await userEvent.keyboard("{Escape}");
    expect(input).toBeInTheDocument();

    status = 204;
    await userEvent.click(save);
    await screen.findByText("Saved.");
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(input).not.toBeInTheDocument());
  });

  it("says what a valid address looks like", async () => {
    server(() => ({ status: 400, body: { code: "InvalidServerAddress" } }));
    renderAt("/admin?tab=server", <App />);

    const input = await screen.findByRole("textbox", { name: "Address" });
    await userEvent.clear(input);
    await userEvent.type(input, "hub.example.com");
    await userEvent.click(screen.getByRole("button", { name: "Save address" }));

    expect(
      await screen.findByText(
        "Enter an address that starts with http:// or https://, without ? or #.",
      ),
    ).toBeInTheDocument();
  });
});
