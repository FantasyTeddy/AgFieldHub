import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { attentionQuery } from "./attention.ts";
import { api, ApiProblem, ensureOk, unwrap } from "./client.ts";
import { farmsQuery, membersQuery, type FarmRole } from "./farms.ts";
import type { components } from "./schema.ts";

export type FarmInvitation = components["schemas"]["FarmInvitationInfo"];
export type NewFarmInvitation = components["schemas"]["NewFarmInvitation"];

/**
 * The invitations of a farm, for its owners (FRM-03). The key begins like that of the members, so that a change refreshes
 * both.
 */
export function farmInvitationsQuery(farmId: string) {
  return queryOptions({
    queryKey: [...membersQuery(farmId).queryKey, "invitations"],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/invitations", {
          params: { path: { farmId } },
        }),
      ),
  });
}

/** Also after a refusal: the lists may be old. */
function useRefreshMembers(farmId: string) {
  const queryClient = useQueryClient();
  return () =>
    queryClient.invalidateQueries({ queryKey: membersQuery(farmId).queryKey });
}

/**
 * Invites someone. While the farm has no name, the invitation gives it one. The callback is also called when the form is gone
 * by then: the link is shown only once.
 */
export function useInviteToFarm(
  farmId: string,
  onInvited: (invitation: NewFarmInvitation) => void,
) {
  const queryClient = useQueryClient();
  const refresh = useRefreshMembers(farmId);
  return useMutation({
    mutationFn: async (body: {
      email: string;
      role: FarmRole;
      farmName: string | null;
    }) =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/invitations", {
          params: { path: { farmId } },
          body,
        }),
      ),
    onSuccess: (invited, { farmName }) => {
      onInvited(invited);
      if (farmName !== null) {
        void queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
        void queryClient.invalidateQueries({
          queryKey: attentionQuery.queryKey,
        });
      }
    },
    onSettled: refresh,
  });
}

/** A new link for an invitation: sent again with email set up, or shown with send set to false. */
export function useRenewFarmInvitation(farmId: string, id: string) {
  const refresh = useRefreshMembers(farmId);
  return useMutation({
    mutationFn: async (send: boolean) =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/invitations/{id}/renew", {
          params: { path: { farmId, id }, query: { send } },
        }),
      ),
    onSettled: refresh,
  });
}

/** Cancels an invitation. The callback is called before the lists are loaded again, which removes the row. */
export function useCancelFarmInvitation(
  farmId: string,
  id: string,
  onCancelled: () => void,
) {
  const refresh = useRefreshMembers(farmId);
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.DELETE("/app/api/farms/{farmId}/invitations/{id}", {
          params: { path: { farmId, id } },
        }),
      ),
    onSuccess: onCancelled,
    onSettled: refresh,
  });
}

/** Joins the farm of an invitation with the account that is logged in. */
export function useJoinFarm() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (token: string) =>
      unwrap(await api.POST("/app/api/invitation/join", { body: { token } })),
    onSuccess: (joined) => {
      queryClient.setQueryData(
        farmsQuery.queryKey,
        (farms) =>
          farms && [...farms.filter(({ id }) => id !== joined.id), joined],
      );
      void queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
      void queryClient.invalidateQueries({ queryKey: attentionQuery.queryKey });
    },
    onError: (error) => {
      // In another tab, the person has joined meanwhile. The page then says so.
      if (error instanceof ApiProblem && error.code === "AlreadyMember") {
        void queryClient.invalidateQueries({ queryKey: ["invitation"] });
      }
    },
  });
}
