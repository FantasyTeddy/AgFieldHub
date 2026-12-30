import type { Page } from "@playwright/test";
import { expect } from "./fixtures.ts";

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
  const farm = /^\/farms\/[^/]+/.exec(new URL(owner.url()).pathname)![0];
  const { link } = await post(owner, `/app/api${farm}/invitations`, {
    email: `invited-${crypto.randomUUID()}@example.com`,
    role: "Member",
    farmName,
  });
  await post(member, "/app/api/invitation/join", {
    token: link?.split("#token=")[1],
  });
}
