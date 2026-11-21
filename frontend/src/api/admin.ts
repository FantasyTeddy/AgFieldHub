import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, unwrap, ensureOk } from "./client.ts";
import type { components } from "./schema.ts";
import { sessionQuery, withAccount } from "./session.ts";

export type AdminUser = components["schemas"]["AdminUser"];
export type LinkInfo = components["schemas"]["LinkInfo"];

/** The accounts of the server, for the admin area (ACC-07). */
export const adminUsersQuery = queryOptions({
  queryKey: ["admin", "users"],
  queryFn: async () => unwrap(await api.GET("/app/api/admin/users")),
});

function useRefreshUsers() {
  const queryClient = useQueryClient();
  return () =>
    queryClient.invalidateQueries({ queryKey: adminUsersQuery.queryKey });
}

export function useSetDisabled(id: string) {
  const refresh = useRefreshUsers();
  return useMutation({
    mutationFn: async (disabled: boolean) =>
      ensureOk(
        await api.PUT("/app/api/admin/users/{id}/disabled", {
          params: { path: { id } },
          body: { disabled },
        }),
      ),
    onSuccess: refresh,
  });
}

export function useSetAdmin(id: string) {
  const refresh = useRefreshUsers();
  return useMutation({
    mutationFn: async (isAdmin: boolean) =>
      ensureOk(
        await api.PUT("/app/api/admin/users/{id}/admin", {
          params: { path: { id } },
          body: { isAdmin },
        }),
      ),
    onSuccess: refresh,
  });
}

export function useCreateResetLink(id: string) {
  return useMutation({
    mutationFn: async () =>
      unwrap(
        await api.POST("/app/api/admin/users/{id}/password-reset-link", {
          params: { path: { id } },
        }),
      ),
  });
}

/** Sets a new password with a reset link, and logs in (ACC-05). */
export function useResetPassword() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (reset: {
      userId: string;
      token: string;
      password: string;
    }) => {
      // Opened from a link, the page may not have fetched the session yet, which hands out the antiforgery token that the
      // request needs.
      await queryClient.fetchQuery(sessionQuery);
      return unwrap(await api.POST("/app/api/password-reset", { body: reset }));
    },
    onSuccess: (session) => {
      queryClient.removeQueries({
        predicate: (query) => query.queryKey[0] !== "session",
      });
      queryClient.setQueryData(
        sessionQuery.queryKey,
        withAccount(session.account),
      );
    },
  });
}
