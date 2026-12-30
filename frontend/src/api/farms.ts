import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { createContext, useCallback, useContext } from "react";
import { useTranslation } from "react-i18next";
import { api, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type Farm = components["schemas"]["FarmInfo"];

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
