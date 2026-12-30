import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { textFor } from "../api/siteTexts.ts";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

/** A text as the server sends it: the languages it is written in. */
const text = (texts: object, serverLanguage = "en") => ({
  texts,
  serverLanguage,
});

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
        return {
          body: texts[request.path.split("/").at(-1) ?? ""] ?? text({}),
        };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      const answer = serverTabAnswer(request);
      if (answer) {
        return answer;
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

  it("has both pages in the account menu when logged in, not below the page", async () => {
    server({
      account: testAccount,
      overview: { privacyPolicy: true, legalNotice: true },
    });
    renderAt("/farms/farm-1/devices", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: /Alex Farmer/ }),
    );

    expect(
      await screen.findByRole("menuitem", { name: "Privacy policy" }),
    ).toHaveAttribute("href", "/privacy");
    expect(
      screen.getByRole("menuitem", { name: "Legal notice" }),
    ).toHaveAttribute("href", "/legal-notice");
    expect(
      screen.queryByRole("navigation", { name: "Legal" }),
    ).not.toBeInTheDocument();
  });

  it("keeps the frame of the app when a legal page opens, so that the focus stays", async () => {
    server({ account: testAccount, overview: { legalNotice: true } });
    renderAt("/farms/farm-1/devices", <App />);
    const menu = await screen.findByRole("button", {
      name: /Alex Farmer/,
    });
    await userEvent.click(menu);
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Legal notice" }),
    );

    await screen.findByRole("heading", { level: 1, name: "Legal notice" });
    expect(menu).toBeInTheDocument();
    await waitFor(() => expect(menu).toHaveFocus());
  });

  it("has only the filled-in page in the account menu", async () => {
    server({ account: testAccount, overview: { legalNotice: true } });
    renderAt("/farms/farm-1/devices", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: /Alex Farmer/ }),
    );

    await screen.findByRole("menuitem", { name: "Legal notice" });
    expect(
      screen.queryByRole("menuitem", { name: "Privacy policy" }),
    ).not.toBeInTheDocument();
  });

  it.each([
    [testAccount, true],
    [null, false],
  ])("is a page of the app only when logged in", async (account, inside) => {
    server({ account, texts: { LegalNotice: text({ en: "Farm Meier" }) } });
    renderAt("/legal-notice", <App />);

    await screen.findByText("Farm Meier");
    expect(screen.queryAllByRole("link", { name: "Fields" }).length > 0).toBe(
      inside,
    );
    expect(
      screen.queryAllByRole("link", { name: "Back to AgFieldHub" }),
    ).toHaveLength(inside ? 0 : 1);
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
      texts: {
        PrivacyPolicy: text({ en: "# Who\n\nIt is **us**.", de: "Wir" }),
      },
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

  it("falls back to another language and marks it", async () => {
    server({ texts: { LegalNotice: text({ de: "Hof Meier" }) } });
    renderAt("/legal-notice", <App />);

    expect(
      (await screen.findByText("Hof Meier")).closest("[lang]"),
    ).toHaveAttribute("lang", "de");
  });

  it.each([
    // The reader's language, then the server's, then English, then the first one.
    ["en", { en: "E", de: "D" }, "de", "en"],
    ["fr", { en: "E", de: "D" }, "de", "de"],
    ["fr", { en: "E", de: "D" }, "fr", "en"],
    ["en", { de: "D" }, "en", "de"],
  ])(
    "for %s, chooses from %o on a server in %s the text in %s",
    (reader, texts, serverLanguage, expected) => {
      expect(textFor({ texts, serverLanguage }, reader)?.language).toBe(
        expected,
      );
    },
  );

  it("uses the language of the account", async () => {
    server({
      account: { ...testAccount, language: "de" },
      texts: {
        LegalNotice: text({ en: "English text", de: "Deutscher Text" }),
      },
    });
    renderAt("/legal-notice", <App />);

    expect(await screen.findByText("Deutscher Text")).toBeInTheDocument();
  });

  it("never interprets HTML, loads no pictures and drops script links", async () => {
    server({
      texts: {
        LegalNotice: text({
          en: 'Text <img src="https://example.com/a.png" alt="html"> <script>x</script>\n\n![picture](https://example.com/b.png)\n\n[click](javascript:alert(1)) and [ok](https://example.com)',
        }),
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
      texts: { LegalNotice: text({ en: "[Call us](tel:+41310000000)" }) },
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
      overview: { welcome: text({ en: "This is **our** server." }) },
    });
    renderAt("/", <App />);

    expect(await screen.findByText("our")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Log in" })).toBeInTheDocument();
  });
});

describe("editing a text", () => {
  const textbox = () => screen.getByRole("textbox", { name: "Text" });

  it("is reached from the Server tab, saves every language and returns to its row", async () => {
    const requests = server({
      account: admin,
      texts: { Welcome: text({ en: "Hello" }) },
    });
    renderAt("/admin?tab=server", <App />);
    const edit = await screen.findByRole("link", {
      name: "Edit: Welcome text",
    });
    expect(
      within(edit.closest("li")!).getByText("English"),
    ).toBeInTheDocument();
    expect(
      within(
        screen.getByRole("link", { name: "Edit: Legal notice" }).closest("li")!,
      ).getByText("Not filled in"),
    ).toBeInTheDocument();
    await userEvent.click(edit);

    expect(await screen.findByRole("textbox", { name: "Text" })).toHaveValue(
      "Hello",
    );
    // Only the language that is written has a tab.
    const languages = screen.getByRole("tablist", {
      name: "Languages of the text",
    });
    expect(within(languages).getAllByRole("tab")).toHaveLength(1);
    await userEvent.click(screen.getByRole("button", { name: "Add language" }));
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Deutsch" }),
    );
    expect(textbox()).toHaveFocus();
    await userEvent.type(textbox(), "Hallo");
    expect(
      screen.queryByRole("button", { name: "Add language" }),
    ).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() =>
      expect(
        screen.getByRole("link", { name: "Edit: Welcome text" }),
      ).toHaveFocus(),
    );
    expect(
      requests.find((request) => request.method === "PATCH"),
    ).toMatchObject({
      path: "/app/api/admin/site-texts/Welcome",
      // Only what was changed: another admin may have changed the rest.
      body: { texts: { de: "Hallo" } },
    });

    // What was typed is saved, so it no longer stands in for the text of the server.
    await userEvent.click(
      screen.getByRole("link", { name: "Edit: Welcome text" }),
    );
    expect(await screen.findByRole("textbox", { name: "Text" })).toHaveValue(
      "Hello",
    );
    expect(
      screen.queryByText("These changes are not saved yet."),
    ).not.toBeInTheDocument();
  });

  it("removes a language, but never the main one", async () => {
    const requests = server({
      account: admin,
      texts: { Welcome: text({ en: "Hello", de: "Hallo" }, "de") },
    });
    renderAt("/admin/texts/welcome", <App />);

    expect(
      await screen.findByRole("tab", { name: /Deutsch\s*Main/ }),
    ).toHaveAttribute("aria-selected", "true");
    expect(
      screen.queryByRole("button", { name: /^Remove/ }),
    ).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("tab", { name: "English" }));
    expect(textbox()).toHaveValue("Hello");
    await userEvent.click(
      screen.getByRole("button", { name: "Remove English" }),
    );
    expect(textbox()).toHaveValue("Hallo");
    expect(textbox()).toHaveFocus();
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() =>
      expect(
        requests.find((request) => request.method === "PATCH")?.body,
      ).toEqual({ texts: { en: "" } }),
    );
  });

  it("shows the preview while typing, with links in a new tab", async () => {
    server({ account: admin });
    renderAt("/admin/texts/legal-notice", <App />);
    await screen.findByRole("textbox", { name: "Text" });
    const preview = screen.getByRole("region", { name: "Preview" });
    expect(preview).toHaveTextContent("Nothing written yet.");

    fireEvent.change(textbox(), {
      target: { value: "Ask [us](https://example.com)" },
    });

    expect(
      await within(preview).findByRole("link", { name: "us" }),
    ).toHaveAttribute("target", "_blank");
  });

  it("inserts the template of the language only into an empty privacy policy", async () => {
    server({
      account: admin,
      texts: { PrivacyPolicy: text({ en: "Our own text" }) },
    });
    renderAt("/admin/texts/privacy", <App />);
    await screen.findByRole("textbox", { name: "Text" });
    expect(
      screen.queryByRole("button", { name: /Insert .* template/ }),
    ).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Add language" }));
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Deutsch" }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Insert German template" }),
    );

    await screen.findByDisplayValue(/Was gespeichert wird/);
    expect(textbox()).toHaveFocus();
    expect(
      await screen.findByRole("heading", { name: "Was gespeichert wird" }),
    ).toBeInTheDocument();
  });

  it.each([
    ["English", "Who runs this server"],
    ["German", "Wer diesen Server betreibt"],
  ])("inserts the %s template of the legal notice", async (name, heading) => {
    server({
      account: admin,
      texts: { LegalNotice: text({}, name === "German" ? "de" : "en") },
    });
    renderAt("/admin/texts/legal-notice", <App />);
    expect(
      await screen.findByText(/depends on your country/),
    ).toBeInTheDocument();

    await userEvent.click(
      screen.getByRole("button", { name: `Insert ${name} template` }),
    );

    expect(
      await screen.findByRole("heading", { name: heading }),
    ).toBeInTheDocument();
  });

  it("offers no template for the welcome text", async () => {
    server({ account: admin });
    renderAt("/admin/texts/welcome", <App />);
    await screen.findByRole("textbox", { name: "Text" });

    expect(
      screen.queryByRole("button", { name: /Insert .* template/ }),
    ).not.toBeInTheDocument();
  });

  it("does not insert a template over what was typed while it loaded", async () => {
    server({ account: admin });
    renderAt("/admin/texts/privacy", <App />);
    await screen.findByRole("textbox", { name: "Text" });

    // Both in the same moment: the template arrives later in any case.
    fireEvent.click(
      screen.getByRole("button", { name: "Insert English template" }),
    );
    fireEvent.change(textbox(), { target: { value: "Mine" } });
    await import("./admin/templates/templates.ts");
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(textbox()).toHaveValue("Mine");
  });

  it("keeps what is not saved while another page is open; Cancel drops it", async () => {
    server({ account: admin });
    renderAt("/admin/texts/legal-notice", <App />);
    await screen.findByRole("textbox", { name: "Text" });
    const leave = () =>
      window.dispatchEvent(new Event("beforeunload", { cancelable: true }));
    expect(leave()).toBe(true);
    await userEvent.type(textbox(), "Not saved");
    expect(leave()).toBe(false);

    await userEvent.click(screen.getByRole("link", { name: "Server" }));
    await screen.findByRole("link", { name: "Edit: Legal notice" });
    // The browser still asks: the text is only kept in this page.
    expect(leave()).toBe(false);
    await userEvent.click(
      screen.getByRole("link", { name: "Edit: Legal notice" }),
    );
    expect(await screen.findByRole("textbox", { name: "Text" })).toHaveValue(
      "Not saved",
    );
    expect(
      screen.getByText("These changes are not saved yet."),
    ).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));
    await userEvent.click(
      await screen.findByRole("link", { name: "Edit: Legal notice" }),
    );
    expect(await screen.findByRole("textbox", { name: "Text" })).toHaveValue(
      "",
    );
  });

  it("keeps typing where it is when a template arrives for another language", async () => {
    server({ account: admin });
    renderAt("/admin/texts/privacy", <App />);
    await screen.findByRole("textbox", { name: "Text" });
    await userEvent.click(screen.getByRole("button", { name: "Add language" }));
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Deutsch" }),
    );

    // In the same moment: the template arrives when the other tab is open.
    fireEvent.click(
      screen.getByRole("button", { name: "Insert German template" }),
    );
    fireEvent.click(screen.getByRole("tab", { name: /English/ }));
    await import("./admin/templates/templates.ts");
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(screen.getByRole("tab", { name: /English/ })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(textbox()).toHaveValue("");
    await userEvent.click(screen.getByRole("tab", { name: "Deutsch" }));
    expect(screen.getByDisplayValue(/Was gespeichert wird/)).toBe(textbox());
  });

  it.each([
    ["the same user", testAccount.id, "Not saved"],
    ["another user", "0195a1b2-0000-7000-8000-000000000002", ""],
  ])(
    "after a session that ended, is still there for %s only",
    async (_, nextId, expected) => {
      let account: object | null = admin;
      let ended = false;
      fakeServer((request) => {
        if (request.path === "/app/api/admin/site-texts/LegalNotice") {
          account = null;
          ended = true;
          return { status: 401 };
        }
        if (request.path === "/app/api/session" && request.method === "POST") {
          account = { ...admin, id: nextId };
        }
        return (
          serverTabAnswer(request) ?? {
            body: {
              account,
              setupRequired: false,
              registrationOpen: false,
              passwordResetByEmail: true,
            },
          }
        );
      });
      renderAt("/admin/texts/legal-notice", <App />);
      await screen.findByRole("textbox", { name: "Text" });
      await userEvent.type(textbox(), "Not saved");
      await userEvent.click(screen.getByRole("button", { name: "Save" }));
      await userEvent.click(
        await screen.findByRole("button", { name: "Log in" }),
      );

      expect(await screen.findByRole("textbox", { name: "Text" })).toHaveValue(
        expected,
      );
      expect(ended).toBe(true);
    },
  );

  it("cannot be cancelled or changed while it is being saved", async () => {
    let finish = () => {};
    const saved = new Promise<void>((resolve) => (finish = resolve));
    fakeServer(async (request) => {
      if (request.method === "PATCH") {
        await saved;
        return { status: 204 };
      }
      return serverTabAnswer(request) ?? { body: { account: admin } };
    });
    renderAt("/admin/texts/privacy", <App />);
    await screen.findByRole("textbox", { name: "Text" });
    await userEvent.click(screen.getByRole("button", { name: "Add language" }));
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Deutsch" }),
    );
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    for (const name of ["Cancel", "Remove Deutsch", "Insert German template"]) {
      expect(screen.getByRole("button", { name })).toBeDisabled();
    }
    expect(textbox()).toHaveAttribute("readonly");
    finish();
    expect(
      await screen.findByRole("link", { name: "Edit: Privacy policy" }),
    ).toBeInTheDocument();
  });

  it("keeps the text when it is refused", async () => {
    server({
      account: admin,
      save: { status: 400, body: { code: "TextTooLong" } },
    });
    renderAt("/admin/texts/legal-notice", <App />);
    await screen.findByRole("textbox", { name: "Text" });
    await userEvent.type(textbox(), "Long");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(
      await screen.findByText(/This text is too long/),
    ).toBeInTheDocument();
    expect(textbox()).toHaveValue("Long");
  });
});
