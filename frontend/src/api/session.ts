import {
  queryOptions,
  useMutation,
  useQueryClient,
  useSuspenseQuery,
  type QueryClient,
} from "@tanstack/react-query";
import { createContext, useContext } from "react";
import {
  api,
  ApiProblem,
  ensureOk,
  unwrap,
  type AccountInfo,
  type SessionInfo,
  type ColorScheme,
  type UnitSystem,
} from "./client.ts";
import type { components } from "./schema.ts";
import { textDraftsKey } from "./textDrafts.ts";

export const sessionQuery = queryOptions({
  queryKey: ["session"],
  queryFn: async () => unwrap(await api.GET("/app/api/session")),
  staleTime: Infinity,
});

/**
 * Sets the logged-in user in the cached session, keeping what it says about the set-up. Without a cached session, the
 * server has been set up, as a user has been logged in.
 */
export function withAccount(account: AccountInfo | null) {
  return (session: SessionInfo | undefined): SessionInfo => ({
    setupRequired: false,
    registrationOpen: false,
    passwordResetByEmail: false,
    ...session,
    account,
  });
}

/** The logged-in user, or null. */
export function useAccount(): AccountInfo | null {
  return useSuspenseQuery(sessionQuery).data.account;
}

/** Whether a forgotten password can be reset by email: email is set up (ACC-05). */
export function usePasswordResetByEmail(): boolean {
  return useSuspenseQuery(sessionQuery).data.passwordResetByEmail;
}

/** Asks for a reset link by email. The answer is the same whether an account exists or not. */
export function useRequestPasswordReset() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (request: { email: string; language: string }) => {
      // Opened directly, the page may not have its antiforgery token yet.
      await queryClient.fetchQuery(sessionQuery);
      ensureOk(
        await api.POST("/app/api/password-reset/request", { body: request }),
      );
    },
  });
}

/** Whether anyone can sign up on this server (ACC-02). */
export function useRegistrationOpen(): boolean {
  return useSuspenseQuery(sessionQuery).data.registrationOpen;
}

/** Whether AgFieldHub still needs its admin account (ACC-01). */
export function useSetupRequired(): boolean {
  return useSuspenseQuery(sessionQuery).data.setupRequired;
}

/** Creates the admin account on the first start and logs in with it (ACC-01). */
export function useSetUp() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (setup: {
      name: string;
      email: string;
      password: string;
      code: string | null;
    }) => unwrap(await api.POST("/app/api/setup", { body: setup })),
    onSuccess: (session) => {
      queryClient.setQueryData(sessionQuery.queryKey, session);
    },
  });
}

/**
 * The logged-in user, for pages that require a login. The login check provides it, so that pages keep the account
 * while they are replaced by the login page when a session ends.
 */
export const AccountContext = createContext<AccountInfo | null>(null);

export function useRequiredAccount(): AccountInfo {
  const account = useContext(AccountContext);
  if (account === null) {
    throw new Error("This page requires a login.");
  }
  return account;
}

/**
 * Data of a previous user must not be shown to the next one. Only texts that are not saved yet stay if the same user logs
 * in again, after a session that ended while typing.
 */
export function forgetUser(queryClient: QueryClient, nextAccountId?: string) {
  queryClient.removeQueries({
    predicate: ({ queryKey: [first, accountId] }) =>
      first !== "session" &&
      !(first === textDraftsKey && accountId === nextAccountId),
  });
}

export function useLogin() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (login: {
      email: string;
      password: string;
      /** Cancels the deletion of the account first (ACC-09). */
      cancelDeletion?: boolean;
    }) => {
      const body = { ...login, cancelDeletion: login.cancelDeletion ?? false };
      try {
        return unwrap(await api.POST("/app/api/session", { body }));
      } catch (error) {
        // The antiforgery token may still belong to a session that has ended. Fetching the session gives a new one;
        // the login is then tried once more.
        if (error instanceof ApiProblem && error.code === "Antiforgery") {
          await queryClient.fetchQuery({ ...sessionQuery, staleTime: 0 });
          return unwrap(await api.POST("/app/api/session", { body }));
        }
        throw error;
      }
    },
    onSuccess: (session) => {
      forgetUser(queryClient, session.account?.id);
      queryClient.setQueryData(sessionQuery.queryKey, session);
    },
  });
}

export function useLogout() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      try {
        ensureOk(await api.DELETE("/app/api/session"));
      } catch (error) {
        // Only a session that has already ended counts as logged out. Otherwise the session may still be valid on the
        // server, and showing the login page would hide that, for example on a shared computer.
        if (!(error instanceof ApiProblem && error.status === 401)) {
          throw error;
        }
      }
    },
    onSuccess: () => {
      forgetUser(queryClient);
      queryClient.setQueryData(sessionQuery.queryKey, withAccount(null));
      // The login page shows whether sign-up is open, which only a fresh session tells.
      void queryClient.invalidateQueries({ queryKey: sessionQuery.queryKey });
    },
  });
}

/**
 * Signs up without an invitation, while the admin allows it (ACC-02): logged in at once, or, with email set up, after the
 * address is confirmed with the link of a mail.
 */
export function useSignUp() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (signUp: {
      name: string;
      email: string;
      password: string;
      language: string;
    }) => {
      // Opened directly, the page may not have its antiforgery token yet.
      await queryClient.fetchQuery(sessionQuery);
      return unwrap(await api.POST("/app/api/registration", { body: signUp }));
    },
    onSuccess: (result) => {
      if (result.session) {
        forgetUser(queryClient);
        queryClient.setQueryData(sessionQuery.queryKey, result.session);
      }
    },
  });
}

export type FarmAtDeletion = components["schemas"]["FarmAtDeletionInfo"];

/** What happens to each farm of the user when they delete their account (FRM-05). */
export const farmsAtDeletionQuery = queryOptions({
  queryKey: ["farmsAtDeletion"],
  queryFn: async () => unwrap(await api.GET("/app/api/account/deletion")),
});

/**
 * Deletes the own account (ACC-09), confirmed with the password: it is locked at once and deleted after 7 days. The session
 * ends, so the login page follows.
 */
export function useDeleteAccount() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: {
      currentPassword: string;
      /** For each farm that would be without an owner (FRM-05). */
      farms: { farmId: string; newOwner: string | null; delete: boolean }[];
    }) => unwrap(await api.POST("/app/api/account/deletion", { body })),
    onSuccess: async () => {
      forgetUser(queryClient);
      await queryClient.invalidateQueries({ queryKey: sessionQuery.queryKey });
    },
  });
}

/** Confirms the address with the link of the confirmation mail, and logs in (ACC-02). */
export function useConfirmAccount() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (confirm: {
      userId: string;
      token: string;
      password: string;
    }) => {
      await queryClient.fetchQuery(sessionQuery);
      return unwrap(
        await api.POST("/app/api/registration/confirm", { body: confirm }),
      );
    },
    onSuccess: (session) => {
      queryClient.setQueryData(sessionQuery.queryKey, session);
    },
  });
}

/** Sends the confirmation mail again. The answer is the same whether an account waits for one or not. */
export function useResendConfirmation() {
  return useMutation({
    mutationFn: async (request: { email: string; language: string }) =>
      ensureOk(
        await api.POST("/app/api/registration/confirmation", { body: request }),
      ),
  });
}

/** Enters or changes the name of the person (FRM-07). The history shows it too. */
export function useSetName() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(await api.PUT("/app/api/account/name", { body: { name } })),
    onSuccess: (account) => {
      queryClient.setQueryData(sessionQuery.queryKey, withAccount(account));
      void queryClient.invalidateQueries({
        predicate: ({ queryKey: [first] }) =>
          first !== "session" && first !== textDraftsKey,
      });
    },
  });
}

export function useSetPreferences() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (preferences: {
      language: string | null;
      unitSystem: UnitSystem;
      colorScheme: ColorScheme;
    }) =>
      unwrap(
        await api.PUT("/app/api/account/preferences", { body: preferences }),
      ),
    // The interface changes only when the server has saved the preferences. Changing it before would show a choice
    // that is lost if the page is reloaded or left while the request is still running.
    onSuccess: (account) =>
      queryClient.setQueryData(sessionQuery.queryKey, withAccount(account)),
  });
}

/**
 * Changes the email address, which is also the login (UI-09): at once, or, with email set up, after it is confirmed with a
 * link sent to it.
 */
export function useChangeEmail() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (change: { email: string; currentPassword: string }) =>
      unwrap(await api.PUT("/app/api/account/email", { body: change })),
    onSuccess: ({ account }) =>
      queryClient.setQueryData(sessionQuery.queryKey, withAccount(account)),
  });
}

/** Changes the email address with the link sent to the new one, and logs in (UI-09). */
export function useConfirmEmailChange() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (confirm: {
      userId: string;
      email: string;
      token: string;
      password: string;
    }) => {
      await queryClient.fetchQuery(sessionQuery);
      return unwrap(
        await api.POST("/app/api/email-change/confirm", { body: confirm }),
      );
    },
    onSuccess: (session) => {
      // Someone else may have been logged in with this browser.
      forgetUser(queryClient, session.account?.id);
      queryClient.setQueryData(sessionQuery.queryKey, session);
    },
  });
}

/** Changes the password; the server ends all other sessions of the account (ADR-0018). */
export function useChangePassword() {
  return useMutation({
    mutationFn: async (change: {
      currentPassword: string;
      newPassword: string;
    }) =>
      ensureOk(await api.PUT("/app/api/account/password", { body: change })),
  });
}
