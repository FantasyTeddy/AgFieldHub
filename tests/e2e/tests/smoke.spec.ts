import { expect, test } from "@playwright/test";

test("the web interface loads", async ({ page }) => {
  await page.goto("/");

  await expect(page.getByRole("heading", { name: "AgFieldHub" })).toBeVisible();
});
