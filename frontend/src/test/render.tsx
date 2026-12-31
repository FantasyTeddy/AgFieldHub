import { render } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { vi } from "vitest";
import { createQueryClient } from "../api/queryClient.ts";
import type { components } from "../api/schema.ts";
import { Providers } from "../Providers.tsx";

type FarmInfo = components["schemas"]["FarmInfo"];
type FarmAtDeletionInfo = components["schemas"]["FarmAtDeletionInfo"];

/** The farm of the logged-in user. It has no name yet, as for every new account. */
export const testFarm: FarmInfo = { id: "farm-1", name: null, role: "Owner" };

const aloneAtDeletion: FarmAtDeletionInfo = {
  id: "farm-1",
  name: null,
  outcome: "Deleted",
  deletionDueAt: null,
  candidates: [],
};

export interface FakeResponse {
  status?: number;
  body?: unknown;
}

/** A request the fake server received. */
export interface ReceivedRequest {
  method: string;
  path: string;
  /** The query string, for example "?page=2". */
  query: string;
  body: unknown;
  headers: Headers;
}

/**
 * Replaces fetch with a fake server. The handler answers each request; requests are recorded for assertions.
 *
 * The user is in one farm, or in those given.
 *
 * Every page asks what needs attention, for the bell in its header (UI-03). The fake server answers that itself, with the given
 * conflicts and other entries, so that handlers need not know about it. The page of a field asks for the other fields too, for
 * possible duplicates: a handler that answers a request for the fields with an account, as it does for paths it does not
 * know, has no fields. In the same way it has an empty overview, which lies behind a window that is opened directly.
 */
export function fakeServer(
  handler: (
    request: ReceivedRequest,
  ) => FakeResponse | undefined | Promise<FakeResponse | undefined>,
  {
    conflicts = [],
    openEntries = [],
    possibleDuplicates = [],
    attention = {},
    farms = [testFarm],
    attentionFails = false,
    siteTexts = {},
    farmsAtDeletion = [aloneAtDeletion],
  }: {
    /** What needs attention in the first farm. */
    conflicts?: unknown[];
    openEntries?: unknown[];
    possibleDuplicates?: unknown[];
    attention?: object;
    farms?: FarmInfo[];
    attentionFails?: boolean;
    /** The operator's texts; none by default (ACC-10). */
    siteTexts?: object;
    /** What happens to the farms when the user deletes their account: the settings ask. By default, the only farm goes too. */
    farmsAtDeletion?: FarmAtDeletionInfo[];
  } = {},
) {
  const requests: ReceivedRequest[] = [];
  vi.stubGlobal("fetch", async (input: Request) => {
    const text = await input.text();
    const request: ReceivedRequest = {
      method: input.method,
      path: new URL(input.url).pathname,
      query: new URL(input.url).search,
      // A form with a file stays as it was sent.
      body: input.headers.get("Content-Type")?.startsWith("multipart/")
        ? text
        : text.length > 0
          ? (JSON.parse(text) as unknown)
          : undefined,
      headers: input.headers,
    };
    requests.push(request);
    // A handler may answer later, for example to test what a page shows while it waits.
    const response =
      request.method === "GET" && request.path === "/app/api/site-texts"
        ? {
            body: {
              privacyPolicy: false,
              legalNotice: false,
              welcome: { texts: {}, serverLanguage: "en" },
              ...siteTexts,
            },
          }
        : request.method === "GET" &&
            request.path === "/app/api/attention" &&
            !attentionFails
          ? {
              body: {
                farms: farms.map(({ id, name, role, deletion }, index) => ({
                  farmId: id,
                  farmName: name,
                  role,
                  locked: !!deletion,
                  conflicts: index === 0 ? conflicts : [],
                  openEntries: index === 0 ? openEntries : [],
                  possibleDuplicates: index === 0 ? possibleDuplicates : [],
                })),
                backups: null,
                newVersion: null,
                ...attention,
              },
            }
          : request.method === "GET" && request.path === "/app/api/farms"
            ? { body: farms }
            : request.method === "GET" &&
                request.path === "/app/api/account/deletion"
              ? { body: farmsAtDeletion }
              : ((await handler(request)) ?? { status: 404 });
    const status = response.status ?? 200;
    if (
      request.path === `/app/api/farms/${testFarm.id}/fields` &&
      status === 200 &&
      !Array.isArray(response.body)
    ) {
      response.body = [];
    }
    if (
      request.path === `/app/api/farms/${testFarm.id}/dashboard` &&
      status === 200 &&
      !("fieldCount" in Object(response.body))
    ) {
      response.body = emptyDashboard;
    }
    return new Response(
      response.body === undefined ? null : JSON.stringify(response.body),
      {
        status,
        headers: { "Content-Type": "application/json" },
      },
    );
  });
  return requests;
}

/** The dashboard of an account without fields and devices, for tests that land on the dashboard. */
export const emptyDashboard = {
  fieldCount: 0,
  conflicts: [],
  possibleDuplicates: [],
  openEntries: [],
  devices: [],
  activity: [],
};

/**
 * What the Server tab reads (ACC-07), for tests that look at one part of it: put it before the last answer of a handler, and
 * answer the part under test yourself.
 */
export function serverTabAnswer({
  path,
}: ReceivedRequest): FakeResponse | undefined {
  switch (path) {
    case "/app/api/admin/settings":
      return {
        body: {
          registrationOpen: false,
          emailConfigured: false,
          email: null,
          serverAddress: "https://hub.example.com",
          serverLanguage: "en",
          logRetentionDays: 7,
        },
      };
    case "/app/api/admin/about":
      return { body: { version: "1.0.0", dataFolder: "/data" } };
    case "/app/api/admin/updates":
      return { body: { enabled: false, updateAvailable: false } };
    case "/app/api/admin/backups":
      return { body: { problem: "None" } };
    case "/app/api/site-texts/Welcome":
    case "/app/api/site-texts/PrivacyPolicy":
    case "/app/api/site-texts/LegalNotice":
      return { body: { texts: {}, serverLanguage: "en" } };
    default:
      return undefined;
  }
}

export const testAccount = {
  id: "0195a1b2-0000-7000-8000-000000000001",
  email: "farmer@example.com",
  name: "Alex Farmer",
  language: "en",
  unitSystem: "Metric" as const,
  colorScheme: "Auto" as const,
  isAdmin: false,
};

/** Renders the user interface at the given address, with all providers. */
export function renderAt(path: string, ui: ReactNode) {
  const queryClient = createQueryClient();
  const view = render(
    <Providers queryClient={queryClient} env="test">
      <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
    </Providers>,
  );
  return { ...view, queryClient };
}
