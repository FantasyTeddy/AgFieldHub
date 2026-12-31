import createClient, { type Middleware } from "openapi-fetch";
import type { components, paths } from "./schema.ts";

export type AccountInfo = components["schemas"]["AccountInfo"];
export type SessionInfo = components["schemas"]["SessionInfo"];
export type ProblemCode = components["schemas"]["ProblemCode"];
export type UnitSystem = components["schemas"]["UnitSystem"];
export type ColorScheme = components["schemas"]["ColorScheme"];

/** A failed request. The web interface shows a translated text for its code. */
export class ApiProblem extends Error {
  readonly code: ProblemCode | "Unexpected";
  readonly status: number;
  /** For TooManyAttempts: how many seconds to wait before trying again. */
  readonly retryAfterSeconds: number | undefined;
  /** For EmailFailed: the mail server's reason, which is technical and not translated. */
  readonly detail: string | undefined;
  /** For DeletionScheduled: the names of the farms deleted together with the account; null for one without a name. */
  readonly farms: (string | null)[];

  constructor(
    status: number,
    code: ProblemCode | "Unexpected",
    retryAfterSeconds?: number,
    detail?: string,
    farms: (string | null)[] = [],
  ) {
    super(`The request failed with status ${status} (${code}).`);
    this.status = status;
    this.code = code;
    this.retryAfterSeconds = retryAfterSeconds;
    this.detail = detail;
    this.farms = farms;
  }
}

/** The server gave no answer at all. */
export class NoAnswer extends Error {
  constructor(cause: unknown) {
    super("The server did not answer.", { cause });
  }
}

/** Reads a cookie that the server made readable for the web interface. */
function readCookie(name: string): string | undefined {
  return document.cookie
    .split("; ")
    .find((cookie) => cookie.startsWith(`${name}=`))
    ?.slice(name.length + 1);
}

// Requests that change data send the antiforgery token from its cookie in a header (ADR-0018).
const antiforgery: Middleware = {
  onRequest({ request }) {
    if (!["GET", "HEAD", "OPTIONS"].includes(request.method)) {
      // Over HTTPS, the server's cookies have a prefix. An older one without it may be left from HTTP.
      const token = readCookie("__Host-XSRF-TOKEN") ?? readCookie("XSRF-TOKEN");
      if (token !== undefined) {
        request.headers.set("X-XSRF-TOKEN", decodeURIComponent(token));
      }
    }
    return request;
  },
};

let onUnauthorized: () => void = () => {};

/** Called when a request fails because the session has ended, for example after 30 days without use. */
export function setUnauthorizedHandler(handler: () => void) {
  onUnauthorized = handler;
}

const unauthorized: Middleware = {
  onResponse({ response, request }) {
    if (
      response.status === 401 &&
      !new URL(request.url).pathname.endsWith("/app/api/session")
    ) {
      onUnauthorized();
    }
    return response;
  },
};

let onFarmRefused: () => void = () => {};

/**
 * Called when something in a farm was not found or not allowed. Someone may have removed the user from the farm meanwhile,
 * changed the role (FRM-02, FRM-04), or deleted the farm (FRM-08).
 */
export function setFarmRefusedHandler(handler: () => void) {
  onFarmRefused = handler;
}

const farmRefused: Middleware = {
  async onResponse({ response, request }) {
    if (
      new URL(request.url).pathname.startsWith("/app/api/farms/") &&
      ([403, 404].includes(response.status) ||
        (response.status === 409 &&
          (await response.clone().text()).includes('"FarmLocked"')))
    ) {
      onFarmRefused();
    }
    return response;
  },
};

/** The web API (ADR-0017). Types are generated from its OpenAPI description. */
export const api = createClient<paths>({
  baseUrl: window.location.origin,
  credentials: "same-origin",
  // Resolved on each request, so that tests can replace fetch.
  fetch: async (request) => {
    try {
      return await globalThis.fetch(request);
    } catch (error) {
      // What fetch throws without an answer. A request that was given up throws something else.
      throw error instanceof TypeError ? new NoAnswer(error) : error;
    }
  },
});
api.use(antiforgery, unauthorized, farmRefused);

// Every problem code of the web API; a new code fails the build until it is added here.
const problemCodes: Record<ProblemCode, true> = {
  Antiforgery: true,
  InvalidLogin: true,
  AccountDisabled: true,
  EmailNotConfirmed: true,
  WrongSetupCode: true,
  AlreadySetUp: true,
  LastAdmin: true,
  RegistrationClosed: true,
  AccountNeeded: true,
  InvalidEmailSettings: true,
  InvalidServerAddress: true,
  InvalidLogRetention: true,
  TextTooLong: true,
  DeletionScheduled: true,
  EmailFailed: true,
  OwnAccount: true,
  InvalidLink: true,
  InvalidRequest: true,
  InvalidName: true,
  NameRequired: true,
  OwnerRequired: true,
  LastOwner: true,
  FarmLocked: true,
  FarmsNeedChoice: true,
  NotAMember: true,
  AlreadyMember: true,
  TooManyFarms: true,
  TooManyInvitations: true,
  InvitationGone: true,
  InvalidDeviceName: true,
  DeviceInHistory: true,
  TooManyAttempts: true,
  AlreadyCurrent: true,
  FieldInTrash: true,
  FieldChanged: true,
  AlreadyResolved: true,
  AlreadyHandled: true,
  NotInTrash: true,
  TrashChanged: true,
  WrongPassword: true,
  InvalidEmail: true,
  EmailTaken: true,
  PasswordTooShort: true,
  PasswordTooCommon: true,
  ImportNotReadable: true,
  ImportPartMissing: true,
  ImportSeveralFiles: true,
  ImportCoordinateSystem: true,
  ImportNoAreas: true,
  ImportTooLarge: true,
};

function isProblemCode(value: unknown): value is ProblemCode {
  return typeof value === "string" && Object.hasOwn(problemCodes, value);
}

/** Returns the data of a response, or throws an {@link ApiProblem}. */
export function unwrap<T>(result: {
  data?: T;
  error?: unknown;
  response: Response;
}): T {
  if (result.response.ok && result.data !== undefined) {
    return result.data;
  }
  throw problemOf(result);
}

/** Checks a response without content, such as 204, or throws an {@link ApiProblem}. */
export function ensureOk(result: { error?: unknown; response: Response }) {
  if (!result.response.ok) {
    throw problemOf(result);
  }
}

function problemOf(result: { error?: unknown; response: Response }) {
  const code =
    typeof result.error === "object" &&
    result.error !== null &&
    "code" in result.error &&
    isProblemCode(result.error.code)
      ? result.error.code
      : "Unexpected";
  const retryAfterSeconds =
    typeof result.error === "object" &&
    result.error !== null &&
    "retryAfterSeconds" in result.error &&
    typeof result.error.retryAfterSeconds === "number"
      ? result.error.retryAfterSeconds
      : undefined;
  const detail =
    typeof result.error === "object" &&
    result.error !== null &&
    "detail" in result.error &&
    typeof result.error.detail === "string"
      ? result.error.detail
      : undefined;
  const farms =
    typeof result.error === "object" &&
    result.error !== null &&
    "farms" in result.error &&
    Array.isArray(result.error.farms)
      ? result.error.farms.map((name) =>
          typeof name === "string" ? name : null,
        )
      : [];
  return new ApiProblem(
    result.response.status,
    code,
    retryAfterSeconds,
    detail,
    farms,
  );
}
