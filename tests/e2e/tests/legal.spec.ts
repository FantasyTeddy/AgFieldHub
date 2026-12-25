import { expect, test } from "./fixtures.ts";
import { startFreshServer, type FreshServer } from "./freshServer.ts";

const admin = {
  email: "admin@example.com",
  password: "the admin password of the legal page test",
};

// A server of its own: the texts would show on the pages of every other test.
test.describe("legal pages (ACC-10)", () => {
  let server: FreshServer;

  test.beforeEach(async () => {
    server = await startFreshServer({
      AgFieldHub__Admin__Email: admin.email,
      AgFieldHub__Admin__Password: admin.password,
    });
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
    await page
      .getByRole("textbox", { name: texts.login.email, exact: true })
      .fill(admin.email);
    await page
      .getByRole("textbox", { name: texts.login.password, exact: true })
      .fill(admin.password);
    await page.getByRole("button", { name: texts.login.submit }).click();
    await expect(
      page.getByRole("heading", { level: 1, name: texts.dashboard.title }),
    ).toBeVisible();

    await page.goto(`${server.url}/admin`);
    await page.getByRole("tab", { name: texts.admin.tabs.texts }).click();
    const edit = (title: string) =>
      page.getByRole("button", {
        name: texts.admin.texts.editOf.replace("{{text}}", title),
      });
    await edit(texts.admin.texts.privacy.title).click();
    await page
      .getByRole("button", { name: texts.admin.texts.template.de })
      .click();
    // The template is loaded only now.
    await expect(
      page.getByRole("textbox", { name: texts.languages.de }),
    ).toHaveValue(/OpenStreetMap/);
    await page.getByRole("button", { name: texts.admin.texts.save }).click();
    await expect(edit(texts.admin.texts.privacy.title)).toBeVisible();
    await edit(texts.admin.texts.welcome.title).click();
    await page
      .getByRole("textbox", { name: texts.languages.en })
      .fill("The server of **Hof Meier**");
    await page.getByRole("button", { name: texts.admin.texts.save }).click();
    await expect(edit(texts.admin.texts.welcome.title)).toBeVisible();
    // Linked for the logged-in admin too.
    await expect(
      page.getByRole("link", { name: texts.legal.privacy }),
    ).toBeVisible();

    const context = await browser.newContext({ locale });
    const visitor = await context.newPage();
    await visitor.goto(server.url);
    await expect(visitor.getByText("Hof Meier")).toBeVisible();
    await visitor.getByRole("link", { name: texts.legal.privacy }).click();
    // Only the German text is filled in, so everyone reads that one.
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
