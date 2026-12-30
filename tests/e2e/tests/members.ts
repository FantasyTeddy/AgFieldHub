import type { Browser, Page } from "@playwright/test";
import {
  enterName,
  expect,
  logIn,
  newUnnamedUser,
  type Texts,
} from "./fixtures.ts";

/** The name the farm of the owner gets with the invitation. */
export const farmName = "Miller Farm";

/** Sends a request of the web interface from a page in which someone is logged in. */
async function post(
  page: Page,
  path: string,
  data: object,
): Promise<{ link?: string }> {
  const cookies = await page.context().cookies();
  const token = cookies.find(({ name }) => name === "XSRF-TOKEN")?.value;
  const response = await page.request.post(path, {
    data,
    headers: { "X-XSRF-TOKEN": decodeURIComponent(token ?? "") },
  });
  expect(response.ok(), path).toBe(true);
  return response.json();
}

/** Makes someone a member of the farm that is open in the page of its owner, with an invitation (FRM-03). */
export async function addMember(owner: Page, member: Page) {
  const farm = farmOf(owner);
  const { link } = await post(owner, `/app/api${farm}/invitations`, {
    email: `invited-${crypto.randomUUID()}@example.com`,
    role: "Member",
    farmName,
  });
  await post(member, "/app/api/invitation/join", {
    token: link?.split("#token=")[1],
  });
}

/** Someone else with a browser of their own, who is a member of the user's farm and has another one. */
export async function openAsMember(
  browser: Browser,
  baseURL: string,
  owner: Page,
  texts: Texts,
  options: Parameters<Browser["newContext"]>[0],
) {
  const member = await newUnnamedUser();
  await enterName(baseURL, member);
  const [a, b, c] = crypto.getRandomValues(new Uint8Array(3));
  const context = await browser.newContext({
    ...options,
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": `10.${a}.${b}.${c}` },
  });
  const page = await context.newPage();
  await logIn(page, member, texts);
  // The farm the account got when it was created is without fields.
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();
  await addMember(owner, page);
  return { member, page };
}

/** The address of the farm that is open. */
export const farmOf = (page: Page) =>
  /^\/farms\/[^/]+/.exec(new URL(page.url()).pathname)![0];
