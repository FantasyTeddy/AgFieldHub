import {
  useQuery,
  useQueryClient,
  useSuspenseQuery,
} from "@tanstack/react-query";
import { useEffect, useMemo, type ReactNode } from "react";
import { useMatch } from "react-router";
import { attentionQuery } from "../api/attention.ts";
import { FarmContext, farmsQuery } from "../api/farms.ts";
import { lastFarm } from "./lastFarm.ts";

/**
 * Knows which farm is open (FRM-06): that of the address, so that browser tabs can show different ones. On pages outside of
 * a farm, it is the last one; without that, the one the user joined first.
 */
export function FarmPlaceProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const { data: farms } = useSuspenseQuery(farmsQuery);
  const opened = useMatch("/farms/:farmId/*")?.params.farmId;
  const find = (id: string | null | undefined) =>
    farms.find((farm) => farm.id === id);
  const farm = find(opened) ?? find(lastFarm()) ?? farms[0] ?? null;

  // The bell asks regularly, and names the farms. When it knows others, someone changed them: in another tab, or an owner.
  const { data: attention } = useQuery(attentionQuery);
  const known = JSON.stringify(farms.map(({ id, name }) => [id, name]));
  const seen =
    attention &&
    JSON.stringify(
      attention.farms.map(({ farmId, farmName }) => [farmId, farmName]),
    );
  useEffect(() => {
    if (seen !== undefined && seen !== known) {
      void queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
    }
  }, [seen, known, queryClient]);

  const place = useMemo(() => ({ farms, farm }), [farms, farm]);
  return <FarmContext value={place}>{children}</FarmContext>;
}
