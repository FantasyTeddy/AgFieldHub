import {
  queryOptions,
  useMutation,
  useQueryClient,
  type QueryClient,
} from "@tanstack/react-query";
import { createContext, useCallback, useContext } from "react";
import { useTranslation } from "react-i18next";
import { api, ensureOk, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type Farm = components["schemas"]["FarmInfo"];
export type FarmRole = components["schemas"]["FarmRole"];
export type FarmMember = components["schemas"]["FarmMemberInfo"];

/** The farms the user is a member of, in the order in which they joined (FRM-01). */
export const farmsQuery = queryOptions({
  queryKey: ["farms"],
  queryFn: async () => unwrap(await api.GET("/app/api/farms")),
});

/** The farms of the user, and the one that is open: that of the address, or the last one on pages outside of a farm. */
export interface FarmPlace {
  farms: Farm[];
  /** Null for someone who is in no farm. */
  farm: Farm | null;
}

export const FarmContext = createContext<FarmPlace | null>(null);

export function useFarmPlace(): FarmPlace {
  const place = useContext(FarmContext);
  if (place === null) {
    throw new Error("Farms are only known to someone who is logged in.");
  }
  return place;
}

/** The id of the open farm, for its pages. */
export function useFarmId(): string {
  const { farm } = useFarmPlace();
  if (farm === null) {
    throw new Error("This page requires a farm.");
  }
  return farm.id;
}

/** Whether the user is an owner of the open farm. Members do not see what only owners can do (FRM-02, FRM-06). */
export function useIsOwner(): boolean {
  return useFarmPlace().farm?.role === "Owner";
}

/** The address of a page in a farm, for example "/farms/123/fields" for "/fields". */
export function farmPath(farmId: string, path: string): string {
  return `/farms/${farmId}${path === "/" ? "" : path}`;
}

/** Gives the addresses of pages in the open farm. */
export function useFarmPath(): (path: string) => string {
  const farmId = useFarmId();
  return useCallback((path) => farmPath(farmId, path), [farmId]);
}

/** The name of a farm. It is "My farm" until an owner gives it one. */
export function useFarmName(): (name: string | null) => string {
  const { t } = useTranslation();
  return (name) => name ?? t("farm.mine");
}

/** Creates a farm, which the user owns. */
export function useCreateFarm() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(await api.POST("/app/api/farms", { body: { name } })),
    onSuccess: (created) => {
      queryClient.setQueryData(farmsQuery.queryKey, (farms) => [
        ...(farms ?? []).filter(({ id }) => id !== created.id),
        created,
      ]);
    },
  });
}

export function useRenameFarm(farmId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (name: string) =>
      unwrap(
        await api.PUT("/app/api/farms/{farmId}/name", {
          params: { path: { farmId } },
          body: { name },
        }),
      ),
    onSuccess: (renamed) => {
      queryClient.setQueryData(farmsQuery.queryKey, (farms) =>
        farms?.map((farm) => (farm.id === renamed.id ? renamed : farm)),
      );
      // The bell names the farms too.
      void queryClient.invalidateQueries({ queryKey: ["fields", "attention"] });
    },
  });
}

/** Deletes the farm after 7 days; it is locked at once (FRM-08). */
export function useDeleteFarm(farmId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/deletion", {
          params: { path: { farmId } },
        }),
      ),
    // The list says who deleted the farm and who can cancel it.
    onSuccess: () => refetchFarms(queryClient),
  });
}

/** Cancels the deletion: the farm is as before. */
export function useCancelFarmDeletion(farmId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.DELETE("/app/api/farms/{farmId}/deletion", {
          params: { path: { farmId } },
        }),
      ),
    onSuccess: () => refetchFarms(queryClient),
  });
}

async function refetchFarms(queryClient: QueryClient) {
  void queryClient.invalidateQueries({ queryKey: ["fields", "attention"] });
  await queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
}

/** The members of a farm (FRM-02). */
export function membersQuery(farmId: string) {
  return queryOptions({
    queryKey: ["members", farmId],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/members", {
          params: { path: { farmId } },
        }),
      ),
  });
}

/** Changes the role of a member, or without a role ends the membership: an owner removes someone, or the user leaves. */
export function useChangeMember(farmId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({
      member,
      role,
    }: {
      member: FarmMember;
      role: FarmRole | null;
    }) => {
      const path = { farmId, userId: member.userId };
      ensureOk(
        role === null
          ? await api.DELETE("/app/api/farms/{farmId}/members/{userId}", {
              params: { path },
            })
          : await api.PUT("/app/api/farms/{farmId}/members/{userId}/role", {
              params: { path },
              body: { role },
            }),
      );
    },
    onSuccess: (_, { member, role }) => {
      if (member.isYou) {
        queryClient.setQueryData(farmsQuery.queryKey, (farms) =>
          farms?.flatMap((farm) =>
            farm.id !== farmId
              ? [farm]
              : role === null
                ? []
                : [{ ...farm, role }],
          ),
        );
        // The bell counts the farms of the user.
        void queryClient.invalidateQueries({
          queryKey: ["fields", "attention"],
        });
      }
    },
    // Also after a refusal: the list may be old.
    onSettled: (_, error, { member, role }) =>
      error === null && member.isYou && role === null
        ? undefined
        : queryClient.invalidateQueries({
            queryKey: membersQuery(farmId).queryKey,
          }),
  });
}
