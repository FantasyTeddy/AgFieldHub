import { enter, enterName, expect, test } from "./fixtures.ts";
import { startFreshServer, type FreshServer } from "./freshServer.ts";

const admin = {
  email: "admin@example.com",
  password: "the admin password of the legal page test",
  name: "Admin",
};

// A server of its own: the texts would show on the pages of every other test.
test.describe("legal pages (ACC-10)", () => {
  let server: FreshServer;

  test.beforeEach(async () => {
    server = await startFreshServer({
      AgFieldHub__Admin__Email: admin.email,
      AgFieldHub__Admin__Password: admin.password,
    });
    await enterName(server.url, admin);
  });

  test.afterEach(() => {
    server.process.kill();
  });

  test("a page filled in from the template is read without login", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    await page.goto(server.url);
    await enter(
      page.getByRole("textbox", { name: texts.login.email, exact: true }),
      admin.email,
    );
    await enter(
      page.getByRole("textbox", { name: texts.login.password, exact: true }),
      admin.password,
    );
    await page.getByRole("button", { name: texts.login.submit }).click();
    await expect(
      page.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();

    await page.goto(`${server.url}/admin`);
    // The admin area takes its main language from this browser: the texts are written in it first.
    await page.getByRole("tab", { name: texts.admin.tabs.server }).click();
    const edit = (title: string) =>
      page.getByRole("link", {
        name: texts.admin.texts.editOf.replace("{{text}}", title),
      });
    const text = page.getByRole("textbox", { name: texts.admin.texts.text });
    const language = locale?.startsWith("de") ? "de" : "en";
    await edit(texts.admin.texts.privacy.title).click();
    await page
      .getByRole("button", { name: texts.admin.texts.template[language] })
      .click();
    // The template is loaded only now.
    await expect(text).toHaveValue(/OpenStreetMap/);
    await page.getByRole("button", { name: texts.admin.texts.save }).click();
    await expect(edit(texts.admin.texts.privacy.title)).toBeFocused();
    await edit(texts.admin.texts.welcome.title).click();
    await enter(text, "The server of **Hof Meier**");
    await page.getByRole("button", { name: texts.admin.texts.save }).click();
    await expect(edit(texts.admin.texts.welcome.title)).toBeFocused();
    await page
      .getByRole("dialog", { name: texts.admin.title })
      .getByRole("button", { name: texts.app.close })
      .click();
    // In the account menu for everyone who is logged in.
    await page.getByRole("button", { name: texts.account.menu }).click();
    await page.getByRole("menuitem", { name: texts.legal.privacy }).click();
    await expect(
      page.getByRole("heading", { level: 1, name: texts.legal.privacy }),
    ).toBeVisible();
    await expect(
      page.getByRole("link", { name: texts.nav.fields }),
    ).toBeVisible();

    const context = await browser.newContext({ locale });
    const visitor = await context.newPage();
    await visitor.goto(server.url);
    await expect(visitor.getByText("Hof Meier")).toBeVisible();
    await visitor.getByRole("link", { name: texts.legal.privacy }).click();
    await expect(
      visitor.getByRole("heading", { level: 2, name: "Cookies" }),
    ).toBeVisible();
    await visitor.getByRole("link", { name: texts.legal.back }).click();
    await expect(
      visitor.getByRole("button", { name: texts.login.submit }),
    ).toBeVisible();
    await context.close();
  });
});
