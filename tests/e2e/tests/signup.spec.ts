import { enter, enterName, expect, test } from "./fixtures.ts";
import { startFreshServer, type FreshServer } from "./freshServer.ts";

const admin = {
  email: "admin@example.com",
  password: "the admin password of the sign-up test",
  name: "Admin",
};

// A server of its own: opening sign-up on the shared server would change the login page of every other test.
test.describe("sign-up (ACC-02)", () => {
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

  test("once the admin opens sign-up, anyone creates an account from the login page", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    // Closed by default: no offer on the login page.
    const visitorContext = await browser.newContext({ locale });
    const visitor = await visitorContext.newPage();
    await visitor.goto(server.url);
    await expect(
      visitor.getByRole("button", { name: texts.login.submit }),
    ).toBeVisible();
    await expect(
      visitor.getByRole("link", { name: texts.login.signUp }),
    ).toHaveCount(0);

    // The login helper opens the shared server, so the form is filled in here.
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
    // The choice shows once the server has saved it.
    const open = page.getByRole("radio", {
      name: texts.admin.registration.open,
    });
    await open.click();
    await expect(open).toBeChecked();
    await expect(
      page.getByText(texts.admin.registration.unchecked),
    ).toBeVisible();

    await visitor.reload();
    await visitor.getByRole("link", { name: texts.login.signUp }).click();
    // The login page has an email field of the same name: wait for the sign-up page before filling in.
    await expect(
      visitor.getByRole("heading", { level: 1, name: texts.signUp.title }),
    ).toBeVisible();
    await enter(
      visitor.getByRole("textbox", { name: texts.name.label }),
      "Ann Newcomer",
    );
    await enter(
      visitor.getByRole("textbox", { name: texts.signUp.email }),
      "new.farmer@example.com",
    );
    await enter(
      visitor.getByRole("textbox", {
        name: texts.signUp.password,
        exact: true,
      }),
      "the password of the new farmer",
    );
    await visitor.getByRole("button", { name: texts.signUp.submit }).click();
    await expect(
      visitor.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await visitorContext.close();
  });
});
