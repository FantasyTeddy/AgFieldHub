import { render } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { vi } from "vitest";
import { createQueryClient } from "../api/queryClient.ts";
import { Providers } from "../Providers.tsx";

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
 * Every page asks what needs attention, for the bell in its header (UI-03). The fake server answers that itself, with the given
 * conflicts and other entries, so that handlers need not know about it.
 */
export function fakeServer(
  handler: (
    request: ReceivedRequest,
  ) => FakeResponse | undefined | Promise<FakeResponse | undefined>,
  {
    conflicts = [],
    attention = {},
    attentionFails = false,
    siteTexts = {},
  }: {
    conflicts?: unknown[];
    attention?: object;
    attentionFails?: boolean;
    /** The operator's texts; none by default (ACC-10). */
    siteTexts?: object;
  } = {},
) {
  const requests: ReceivedRequest[] = [];
  vi.stubGlobal("fetch", async (input: Request) => {
    const text = await input.text();
    const request: ReceivedRequest = {
      method: input.method,
      path: new URL(input.url).pathname,
      query: new URL(input.url).search,
      body: text.length > 0 ? (JSON.parse(text) as unknown) : undefined,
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
              welcome: { en: null, de: null },
              ...siteTexts,
            },
          }
        : request.method === "GET" &&
            request.path === "/app/api/attention" &&
            !attentionFails
          ? {
              body: {
                conflicts,
                openEntries: [],
                possibleDuplicates: [],
                backups: null,
                newVersion: null,
                ...attention,
              },
            }
          : ((await handler(request)) ?? { status: 404 });
    const status = response.status ?? 200;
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

export const testAccount = {
  id: "0195a1b2-0000-7000-8000-000000000001",
  email: "farmer@example.com",
  language: "en",
  unitSystem: "Metric" as const,
  colorScheme: "Auto" as const,
  isAdmin: false,
};

/** Renders the user interface at the given address, with all providers. */
export function renderAt(path: string, ui: ReactNode) {
  return render(
    <Providers queryClient={createQueryClient()} env="test">
      <MemoryRouter initialEntries={[path]}>{ui}</MemoryRouter>
    </Providers>,
  );
}
