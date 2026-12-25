import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const none = { en: null, de: null };

/** A server with the given texts; logged in with an account, or not. */
function server({
  account = null,
  overview = {},
  texts = {},
  save = { status: 204 },
}: {
  account?: object | null;
  overview?: object;
  texts?: Record<string, object>;
  save?: { status: number; body?: object };
} = {}) {
  return fakeServer(
    (request) => {
      if (request.path.startsWith("/app/api/admin/site-texts/")) {
        return save;
      }
      if (request.path.startsWith("/app/api/site-texts/")) {
        return { body: texts[request.path.split("/").at(-1) ?? ""] ?? none };
      }
      if (request.path === "/app/api/dashboard") {
        return { body: emptyDashboard };
      }
      if (request.path === "/app/api/admin/backups") {
        return { body: { problem: "None" } };
      }
      return {
        body: {
          account,
          setupRequired: false,
          registrationOpen: false,
          passwordResetByEmail: true,
        },
      };
    },
    { siteTexts: overview },
  );
}

const admin = { ...testAccount, isAdmin: true };

describe("legal pages (ACC-10)", () => {
  it.each(["/", "/forgot-password", "/sign-up", "/reset-password"])(
    "links the filled-in page from %s without login",
    async (path) => {
      server({ overview: { privacyPolicy: true } });
      renderAt(path, <App />);

      expect(
        await screen.findByRole("link", { name: "Privacy policy" }),
      ).toHaveAttribute("href", "/privacy");
      expect(
        screen.queryByRole("link", { name: "Legal notice" }),
      ).not.toBeInTheDocument();
    },
  );

  it("links both pages when logged in", async () => {
    server({
      account: testAccount,
      overview: { privacyPolicy: true, legalNotice: true },
    });
    renderAt("/settings", <App />);

    const legal = await screen.findByRole("navigation", { name: "Legal" });
    expect(within(legal).getAllByRole("link")).toHaveLength(2);
  });

  it("shows no links while nothing is filled in", async () => {
    const requests = server();
    renderAt("/", <App />);

    await screen.findByRole("button", { name: "Log in" });
    expect(requests.map((request) => request.path)).toContain(
      "/app/api/site-texts",
    );
    expect(
      screen.queryByRole("navigation", { name: "Legal" }),
    ).not.toBeInTheDocument();
  });

  it("shows the page as formatted text, below the page's own heading", async () => {
    server({
      texts: { PrivacyPolicy: { en: "# Who\n\nIt is **us**.", de: "Wir" } },
    });
    renderAt("/privacy", <App />);

    expect(
      await screen.findByRole("heading", { level: 2, name: "Who" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 1, name: "Privacy policy" }),
    ).toBeInTheDocument();
    expect(screen.getByText("us").tagName).toBe("STRONG");
    expect(screen.queryByText("Wir")).not.toBeInTheDocument();
  });

  it("falls back to the other language and marks it", async () => {
    server({ texts: { LegalNotice: { en: null, de: "Hof Meier" } } });
    renderAt("/legal-notice", <App />);

    expect(
      (await screen.findByText("Hof Meier")).closest("[lang]"),
    ).toHaveAttribute("lang", "de");
  });

  it("uses the language of the account", async () => {
    server({
      account: { ...testAccount, language: "de" },
      texts: { LegalNotice: { en: "English text", de: "Deutscher Text" } },
    });
    renderAt("/legal-notice", <App />);

    expect(await screen.findByText("Deutscher Text")).toBeInTheDocument();
  });

  it("never interprets HTML, loads no pictures and drops script links", async () => {
    server({
      texts: {
        LegalNotice: {
          en: 'Text <img src="https://example.com/a.png" alt="html"> <script>x</script>\n\n![picture](https://example.com/b.png)\n\n[click](javascript:alert(1)) and [ok](https://example.com)',
          de: null,
        },
      },
    });
    const { container } = renderAt("/legal-notice", <App />);

    expect(await screen.findByRole("link", { name: "ok" })).toHaveAttribute(
      "href",
      "https://example.com",
    );
    expect(container.querySelector("img, script")).toBeNull();
    // Not a link at all, rather than one that leads nowhere.
    expect(screen.getAllByRole("link", { name: /ok|click/ })).toHaveLength(1);
    expect(screen.getByText(/click/)).toBeInTheDocument();
  });

  it("links phone numbers", async () => {
    server({
      texts: { LegalNotice: { en: "[Call us](tel:+41310000000)", de: null } },
    });
    renderAt("/legal-notice", <App />);

    expect(
      await screen.findByRole("link", { name: "Call us" }),
    ).toHaveAttribute("href", "tel:+41310000000");
  });
});

describe("welcome text", () => {
  it("shows on the login page", async () => {
    server({
      overview: { welcome: { en: "This is **our** server.", de: null } },
    });
    renderAt("/", <App />);

    expect(await screen.findByText("our")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Log in" })).toBeInTheDocument();
  });
});

describe("Texts tab", () => {
  it("saves both languages of a text", async () => {
    const requests = server({
      account: admin,
      texts: { Welcome: { en: "Hello", de: null } },
    });
    renderAt("/admin?tab=texts", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Edit: Welcome text" }),
    );
    const english = screen.getByRole("textbox", { name: "English" });
    expect(english).toHaveValue("Hello");
    expect(english).toHaveFocus();
    await userEvent.type(
      screen.getByRole("textbox", { name: "Deutsch" }),
      "Hallo",
    );
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(
      await screen.findByRole("button", { name: "Edit: Welcome text" }),
    ).toHaveFocus();
    expect(requests.find((request) => request.method === "PUT")).toMatchObject({
      path: "/app/api/admin/site-texts/Welcome",
      body: { en: "Hello", de: "Hallo" },
    });
  });

  it("inserts a template only into an empty privacy policy, and previews it", async () => {
    server({
      account: admin,
      texts: { PrivacyPolicy: { en: "Our own text", de: null } },
    });
    renderAt("/admin?tab=texts", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Edit: Privacy policy" }),
    );
    expect(
      screen.queryByRole("button", { name: "Insert English template" }),
    ).not.toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Insert German template" }),
    );
    const german = screen.getByRole<HTMLTextAreaElement>("textbox", {
      name: "Deutsch",
    });
    await screen.findByDisplayValue(/Was gespeichert wird/);
    expect(german.value).toContain("OpenStreetMap");
    expect(german).toHaveFocus();

    await userEvent.click(screen.getByRole("button", { name: "Preview" }));
    const preview = await screen.findByRole("region", {
      name: "Preview, Deutsch",
    });
    expect(
      await within(preview).findByRole("heading", {
        name: "Was gespeichert wird",
      }),
    ).toBeInTheDocument();
    expect(within(preview).getByRole("link")).toHaveAttribute(
      "target",
      "_blank",
    );
  });

  it("does not insert a template over what was typed while it loaded", async () => {
    server({ account: admin });
    renderAt("/admin?tab=texts", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: "Edit: Privacy policy" }),
    );
    const english = screen.getByRole("textbox", { name: "English" });

    // Both in the same moment: the template arrives later in any case.
    fireEvent.click(
      screen.getByRole("button", { name: "Insert English template" }),
    );
    fireEvent.change(english, { target: { value: "Mine" } });
    await import("./admin/privacyTemplate/templates.ts");
    await waitFor(() => expect(english).toHaveFocus());

    expect(english).toHaveValue("Mine");
  });

  it("keeps a text that is not saved while another tab is open", async () => {
    server({ account: admin });
    renderAt("/admin?tab=texts", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: "Edit: Legal notice" }),
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "English" }),
      "Not saved",
    );

    await userEvent.click(screen.getByRole("tab", { name: "Server" }));
    await waitFor(() =>
      expect(
        screen.queryByRole("textbox", { name: "English" }),
      ).not.toBeInTheDocument(),
    );
    await userEvent.click(screen.getByRole("tab", { name: "Texts" }));

    expect(screen.getByRole("textbox", { name: "English" })).toHaveValue(
      "Not saved",
    );
  });

  it("keeps the text when it is refused", async () => {
    server({
      account: admin,
      save: { status: 400, body: { code: "TextTooLong" } },
    });
    renderAt("/admin?tab=texts", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Edit: Legal notice" }),
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "English" }),
      "Long",
    );
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(
      await screen.findByText(/This text is too long/),
    ).toBeInTheDocument();
    expect(screen.getByRole("textbox", { name: "English" })).toHaveValue(
      "Long",
    );
  });
});
