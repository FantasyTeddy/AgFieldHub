import {
  queryOptions,
  useMutation,
  useQueryClient,
  useSuspenseQuery,
} from "@tanstack/react-query";
import { createContext, useContext } from "react";
import {
  api,
  ensureOk,
  unwrap,
  type AccountInfo,
  type ColorScheme,
  type UnitSystem,
} from "./client.ts";

export const sessionQuery = queryOptions({
  queryKey: ["session"],
  queryFn: async () => unwrap(await api.GET("/app/api/session")),
  staleTime: Infinity,
});

/** The logged-in user, or null. */
export function useAccount(): AccountInfo | null {
  return useSuspenseQuery(sessionQuery).data.account;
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

export function useLogin() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (login: { email: string; password: string }) =>
      unwrap(await api.POST("/app/api/session", { body: login })),
    onSuccess: (session) => {
      // Data of a previous user must not be shown to the next one.
      queryClient.removeQueries({
        predicate: (query) => query.queryKey[0] !== "session",
      });
      queryClient.setQueryData(sessionQuery.queryKey, session);
    },
  });
}

export function useLogout() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => ensureOk(await api.DELETE("/app/api/session")),
    onSettled: () => {
      queryClient.removeQueries({
        predicate: (query) => query.queryKey[0] !== "session",
      });
      queryClient.setQueryData(sessionQuery.queryKey, { account: null });
    },
  });
}

export function useSetPreferences() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (preferences: {
      language: string;
      unitSystem: UnitSystem;
      colorScheme: ColorScheme;
    }) =>
      unwrap(
        await api.PUT("/app/api/account/preferences", { body: preferences }),
      ),
    // The interface changes only when the server has saved the preferences. Changing it before would show a choice
    // that is lost if the page is reloaded or left while the request is still running.
    onSuccess: (account) =>
      queryClient.setQueryData(sessionQuery.queryKey, { account }),
  });
}
