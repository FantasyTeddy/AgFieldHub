import {
  queryOptions,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { attentionQuery } from "./attention.ts";
import { api, unwrap, ensureOk } from "./client.ts";
import type { components } from "./schema.ts";
import {
  forgetUser,
  sessionQuery,
  useAccount,
  withAccount,
} from "./session.ts";
import { siteTextsQuery } from "./siteTexts.ts";

export type AdminUser = components["schemas"]["AdminUser"];
export type LinkInfo = components["schemas"]["LinkInfo"];
export type InvitationInfo = components["schemas"]["InvitationInfo"];
export type NewInvitation = components["schemas"]["NewInvitation"];
export type InvitedToFarm = components["schemas"]["InvitedToFarm"];

/** Open invitations whose address contains the search, for the admin area (ACC-05). */
export function invitationsQuery(search: string) {
  return queryOptions({
    queryKey: ["admin", "invitations", search],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/admin/invitations", {
          params: { query: { search } },
        }),
      ),
  });
}

function useRefreshInvitations() {
  const queryClient = useQueryClient();
  // An accepted or new invitation changes the accounts too.
  return () => queryClient.invalidateQueries({ queryKey: ["admin"] });
}

export function useInvite() {
  const refresh = useRefreshInvitations();
  return useMutation({
    mutationFn: async (email: string) =>
      unwrap(await api.POST("/app/api/admin/invitations", { body: { email } })),
    onSuccess: refresh,
  });
}

/** A new link for an invitation: sent again with email set up, or shown with send set to false. */
export function useRenewInvitation(id: string) {
  const refresh = useRefreshInvitations();
  return useMutation({
    mutationFn: async (send: boolean) =>
      unwrap(
        await api.POST("/app/api/admin/invitations/{id}/renew", {
          params: { path: { id }, query: { send } },
        }),
      ),
    onSuccess: refresh,
  });
}

export function useCancelInvitation(id: string) {
  const refresh = useRefreshInvitations();
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.DELETE("/app/api/admin/invitations/{id}", {
          params: { path: { id } },
        }),
      ),
    onSuccess: refresh,
  });
}

/** The server settings of the admin area (ACC-07). */
export const settingsQuery = queryOptions({
  queryKey: ["admin", "settings"],
  queryFn: async () => unwrap(await api.GET("/app/api/admin/settings")),
});

export type EmailSettings = components["schemas"]["EmailSettingsRequest"];

function useRefreshSettings() {
  const queryClient = useQueryClient();
  return () =>
    queryClient.invalidateQueries({ queryKey: settingsQuery.queryKey });
}

/** Changes how long log files are kept (NFR-12). */
export function useSetLogRetention() {
  const refresh = useRefreshSettings();
  return useMutation({
    mutationFn: async (days: number) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/log-retention", {
          body: { days },
        }),
      ),
    onSuccess: refresh,
  });
}

/** Changes the server address, which links in mails lead to (ACC-05). */
export function useSetServerAddress() {
  const refresh = useRefreshSettings();
  return useMutation({
    mutationFn: async (address: string) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/server-address", {
          body: { address },
        }),
      ),
    onSuccess: refresh,
  });
}

/** Changes the main language of the server, which also decides which of the operator's texts visitors see. */
export function useSetServerLanguage() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (language: string) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/server-language", {
          body: { language },
        }),
      ),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: settingsQuery.queryKey }),
        queryClient.invalidateQueries({ queryKey: siteTextsQuery.queryKey }),
      ]),
  });
}

/** Sets up or changes email (ACC-05). */
export function useSaveEmail() {
  const refresh = useRefreshSettings();
  return useMutation({
    mutationFn: async (settings: EmailSettings) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/email", { body: settings }),
      ),
    onSuccess: refresh,
  });
}

export function useClearEmail() {
  const refresh = useRefreshSettings();
  return useMutation({
    mutationFn: async () =>
      ensureOk(await api.DELETE("/app/api/admin/settings/email")),
    onSuccess: refresh,
  });
}

/** Sends a test mail to the admin. */
export function useTestEmail() {
  return useMutation({
    mutationFn: async () =>
      ensureOk(await api.POST("/app/api/admin/settings/email/test")),
  });
}

/** Opens or closes sign-up (ACC-02). */
export function useSetRegistration() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (open: boolean) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/registration", {
          body: { open },
        }),
      ),
    onSuccess: () =>
      queryClient.invalidateQueries({ queryKey: settingsQuery.queryKey }),
  });
}

/** Lets owners of farms bring in people without an account, or not (ACC-02, FRM-03). */
export function useSetOwnersInvite() {
  const refresh = useRefreshSettings();
  return useMutation({
    mutationFn: async (newAccounts: boolean) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/owners-invite", {
          body: { newAccounts },
        }),
      ),
    onSuccess: refresh,
  });
}

/** A page of the accounts whose address contains the search, newest first, for the admin area (ACC-07). */
export function adminUsersQuery(search: string, page: number) {
  return queryOptions({
    queryKey: ["admin", "users", search, page],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/admin/users", {
          params: { query: { search, page } },
        }),
      ),
  });
}

/** One account. Its key begins like that of the list, so that a change refreshes both. */
export function adminUserQuery(id: string) {
  return queryOptions({
    queryKey: ["admin", "users", { id }],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/admin/users/{id}", {
          params: { path: { id } },
        }),
      ),
  });
}

function useRefreshUsers() {
  const queryClient = useQueryClient();
  return () => queryClient.invalidateQueries({ queryKey: ["admin", "users"] });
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

/** Schedules the deletion of an account, or cancels it (ACC-09). */
export function useSetDeletion(id: string) {
  const refresh = useRefreshUsers();
  return useMutation({
    mutationFn: async (deleted: boolean) =>
      deleted
        ? ensureOk(
            await api.POST("/app/api/admin/users/{id}/deletion", {
              params: { path: { id } },
            }),
          )
        : ensureOk(
            await api.DELETE("/app/api/admin/users/{id}/deletion", {
              params: { path: { id } },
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

/** A password reset link: sent with email set up, or shown with send set to false. */
export function useCreateResetLink(id: string) {
  return useMutation({
    mutationFn: async (send: boolean) =>
      unwrap(
        await api.POST("/app/api/admin/users/{id}/password-reset-link", {
          params: { path: { id }, query: { send } },
        }),
      ),
  });
}

/**
 * What an invitation is for: an account with its address, or a farm. For a farm, it also depends on who is logged in, who may
 * be a member already.
 */
export function useInvitationLookup(token: string | null, enabled: boolean) {
  const queryClient = useQueryClient();
  const userId = useAccount()?.id ?? null;
  return useQuery({
    queryKey: ["invitation", token, userId],
    enabled: enabled && token !== null,
    retry: false,
    queryFn: async () => {
      // A page opened from a link has to fetch the session first, for the antiforgery token.
      await queryClient.fetchQuery(sessionQuery);
      return unwrap(
        await api.POST("/app/api/invitation/lookup", {
          body: { token: token ?? "" },
        }),
      );
    },
  });
}

/** Creates the account of an invitation and logs in (ACC-02). */
export function useAcceptInvitation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (accept: {
      token: string;
      name: string;
      password: string;
    }) =>
      unwrap(await api.POST("/app/api/invitation/accept", { body: accept })),
    onSuccess: (session) => {
      // Someone else may have been logged in with this browser.
      forgetUser(queryClient, session.account?.id);
      queryClient.setQueryData(
        sessionQuery.queryKey,
        withAccount(session.account),
      );
    },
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

export type BackupStatus = components["schemas"]["BackupStatusInfo"];

/** The state of the backups (OPS-03). Asked again every few seconds while a backup is being made. */
export const backupsQuery = queryOptions({
  queryKey: ["admin", "backups"],
  queryFn: async () => unwrap(await api.GET("/app/api/admin/backups")),
  refetchInterval: (query) => (query.state.data?.running ? 2000 : false),
});

/** "Back up now": starts a backup in the background. */
/** Whether the backups need the admin's attention: the mark on the Backups tab (M4). */
export function useBackupProblem() {
  const { data } = useQuery(backupsQuery);
  return data !== undefined && data.problem !== "None";
}

export function useBackUpNow() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => ensureOk(await api.POST("/app/api/admin/backups")),
    onSuccess: () =>
      queryClient.invalidateQueries({ queryKey: backupsQuery.queryKey }),
  });
}

export const aboutQuery = queryOptions({
  queryKey: ["admin", "about"],
  queryFn: async () => unwrap(await api.GET("/app/api/admin/about")),
  staleTime: Infinity,
});

export type UpdateStatus = components["schemas"]["UpdateStatus"];

/** The update notice (OPS-06). Asked again every few seconds until the first check has ended. */
export const updatesQuery = queryOptions({
  queryKey: ["admin", "updates"],
  queryFn: async () => unwrap(await api.GET("/app/api/admin/updates")),
  refetchInterval: ({ state: { data } }) =>
    data?.enabled && !data.checkedAt && !data.failed ? 5000 : false,
});

export function useSetUpdateCheck() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (enabled: boolean) =>
      ensureOk(
        await api.PUT("/app/api/admin/settings/update-check", {
          body: { enabled },
        }),
      ),
    // The bell shows a new version too.
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: updatesQuery.queryKey }),
        queryClient.invalidateQueries({ queryKey: attentionQuery.queryKey }),
      ]),
  });
}
