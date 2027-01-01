import { enter, allTexts, expect, logIn, test } from "./fixtures.ts";

test.describe("login and navigation", () => {
  test("a wrong password is rejected (ACC-04)", async ({
    page,
    user,
    texts,
  }) => {
    await logIn(page, { ...user, password: "not the password" }, texts);

    await expect(page.getByRole("alert")).toHaveText(texts.errors.InvalidLogin);
    await expect(
      page.getByRole("heading", { name: texts.login.title }),
    ).toBeVisible();
  });

  test("the main navigation leads to every area (UI-01, UI-07)", async ({
    loggedIn: page,
    texts,
    phone,
  }) => {
    const navigation = page.getByRole("navigation", { name: texts.nav.label });
    await expect(navigation).toBeVisible();

    if (phone) {
      // On phones, the navigation is a bar at the bottom of the screen.
      const box = await navigation.boundingBox();
      const viewport = page.viewportSize()!;
      expect(box!.y + box!.height).toBeGreaterThanOrEqual(viewport.height - 1);
    }

    for (const [label, heading] of [
      [texts.nav.fields, texts.fields.title],
      [texts.nav.devices, texts.devices.title],
      // A new account sees its first steps.
      [texts.nav.dashboard, texts.dashboard.welcome.title],
    ] as const) {
      await navigation.getByRole("link", { name: label }).click();
      await expect(
        page.getByRole("heading", { level: 1, name: heading }),
      ).toBeVisible();
      await expect(
        navigation.getByRole("link", { name: label }),
      ).toHaveAttribute("aria-current", "page");
    }

    // Nothing is wider than the screen (UI-07).
    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - window.innerWidth,
    );
    expect(overflow).toBeLessThanOrEqual(0);
  });

  test("the navigation can be used with the keyboard (NFR-09)", async ({
    loggedIn: page,
    texts,
    browserName,
  }) => {
    // The first Tab reaches the link that skips to the content. WebKit, like Safari, skips links on Tab by default.
    if (browserName !== "webkit") {
      await page.keyboard.press("Tab");
      await expect(
        page.getByRole("link", { name: texts.app.skipToContent }),
      ).toBeFocused();
    }

    const devices = page
      .getByRole("navigation", { name: texts.nav.label })
      .getByRole("link", { name: texts.nav.devices });
    await devices.focus();
    await page.keyboard.press("Enter");
    await expect(
      page.getByRole("heading", { level: 1, name: texts.devices.title }),
    ).toBeVisible();
  });

  test("the user chooses the language (LANG-01)", async ({
    loggedIn: page,
    texts,
    language,
  }) => {
    const other = language === "de" ? "en" : "de";
    await page.goto("/settings");

    await page
      .getByRole("radiogroup", { name: texts.settings.language })
      .getByText(texts.languages[other])
      .click();

    const otherTexts = allTexts[other];
    await expect(
      page.getByRole("heading", { level: 1, name: otherTexts.settings.title }),
    ).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("lang", other);

    // The choice is kept for the next visit.
    await page.reload();
    await expect(
      page.getByRole("heading", { level: 1, name: otherTexts.settings.title }),
    ).toBeVisible();
  });

  test("logging out from any page shows the login page (ACC-04)", async ({
    loggedIn: page,
    texts,
  }) => {
    await page.goto("/fields");

    await page
      .getByRole("button", { name: new RegExp(`^${texts.account.menu}`) })
      .click();
    await page.getByRole("menuitem", { name: texts.account.logout }).click();

    await expect(
      page.getByRole("heading", { name: texts.login.title }),
    ).toBeVisible();
    await page.reload();
    await expect(
      page.getByRole("heading", { name: texts.login.title }),
    ).toBeVisible();
  });

  test("no resources are loaded from other servers (NFR-13)", async ({
    page,
    user,
    texts,
    baseURL,
  }) => {
    const origin = new URL(baseURL!).origin;
    const foreign: string[] = [];
    page.on("request", (request) => {
      if (new URL(request.url()).origin !== origin) {
        foreign.push(request.url());
      }
    });

    await logIn(page, user, texts);
    await expect(
      page.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await page.goto("/settings");
    await expect(
      page.getByRole("heading", { level: 1, name: texts.settings.title }),
    ).toBeVisible();

    expect(foreign).toEqual([]);
  });
});

test("the colour scheme follows the device or the user's choice (UI-09)", async ({
  loggedIn: page,
  texts,
}) => {
  const html = page.locator("html");

  // Automatic follows the device's setting.
  await page.emulateMedia({ colorScheme: "dark" });
  await expect(html).toHaveAttribute("data-mantine-color-scheme", "dark");
  await page.emulateMedia({ colorScheme: "light" });
  await expect(html).toHaveAttribute("data-mantine-color-scheme", "light");

  // A chosen scheme applies regardless of the device, also after reloading.
  await page.goto("/settings");
  const dark = page.getByRole("radio", { name: texts.settings.colorDark });
  const schemes = page.getByRole("radiogroup", {
    name: texts.settings.colorScheme,
  });
  await schemes.getByText(texts.settings.colorDark).click();
  await expect(dark).toBeChecked();
  await expect(html).toHaveAttribute("data-mantine-color-scheme", "dark");
  await page.reload();
  await expect(html).toHaveAttribute("data-mantine-color-scheme", "dark");

  const auto = page.getByRole("radio", { name: texts.settings.colorAuto });
  await schemes.getByText(texts.settings.colorAuto).click();
  await expect(auto).toBeChecked();
  await expect(html).toHaveAttribute("data-mantine-color-scheme", "light");
});

test("after the session has ended, the user can log in again without reloading (ACC-04)", async ({
  loggedIn: page,
  user,
  texts,
}) => {
  // The session ends while the page stays open, for example after 30 days without use.
  await page.context().clearCookies({ name: "AgFieldHub.Session" });

  // The next request finds no session and shows the login page.
  await page
    .getByRole("navigation", { name: texts.nav.label })
    .getByRole("link", { name: texts.nav.devices })
    .click();
  await expect(
    page.getByRole("heading", { name: texts.login.title }),
  ).toBeVisible();

  await enter(
    page.getByRole("textbox", { name: texts.login.email, exact: true }),
    user.email,
  );
  await enter(
    page.getByRole("textbox", { name: texts.login.password, exact: true }),
    user.password,
  );
  await page.getByRole("button", { name: texts.login.submit }).click();

  await expect(
    page.getByRole("heading", { level: 1, name: texts.devices.title }),
  ).toBeVisible();
});

test("without the server, the page stays and says so until the server is back", async ({
  loggedIn: page,
  texts,
}) => {
  const heading = page.getByRole("heading", { level: 1 });
  await expect(heading).toBeVisible();
  const note = page.getByRole("alert").filter({
    hasText: texts.unreachable.title,
  });
  let back = false;
  let waiting = 0;
  let answer = () => {};
  const clicked = new Promise<void>((resolve) => {
    answer = resolve;
  });
  await page.route("**/app/api/**", async (route) => {
    if (back) {
      waiting++;
      await clicked;
      await route.continue();
    } else {
      await route.abort();
    }
  });
  // The next regular question gets no answer.
  await expect(note).toBeVisible({ timeout: 25_000 });
  await expect(heading).toBeVisible();

  // The answers wait until the button is clicked: the page also notices by itself that the server is back, and the note would
  // be gone.
  back = true;
  const before = waiting;
  await note.getByRole("button", { name: texts.unreachable.tryAgain }).click();
  await expect.poll(() => waiting).toBeGreaterThan(before);
  await expect(note).toBeVisible();
  answer();
  await expect(note).toBeHidden();
});

test("the account menu works on devices that ask for reduced motion (NFR-09)", async ({
  loggedIn: page,
  texts,
}) => {
  await page.emulateMedia({ reducedMotion: "reduce" });

  await page
    .getByRole("button", { name: new RegExp(`^${texts.account.menu}`) })
    .click();
  // Opened with the mouse, no item looks chosen; the arrow keys mark one.
  const first = page.getByRole("menuitem", { name: texts.nav.settings });
  const none = "rgba(0, 0, 0, 0)";
  await expect(first).toHaveCSS("background-color", none);
  // WebKit does not focus a clicked button. A key pressed before the menu has the focus closes it.
  await expect(first).toBeFocused();
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press("ArrowUp");
  await expect(first).not.toHaveCSS("background-color", none);
  await first.click();

  await expect(
    page.getByRole("heading", { level: 1, name: texts.settings.title }),
  ).toBeVisible();
});
