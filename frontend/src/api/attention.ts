import { queryOptions } from "@tanstack/react-query";
import { api, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type Attention = components["schemas"]["AttentionInfo"];

/**
 * What needs attention in all farms of the user, for the bell in the header of every page (UI-03). Asked again regularly
 * (ADR-0017); below the fields' key, so that resolving a conflict, reviewing an upload or dismissing a duplicate refreshes
 * it at once.
 */
export const attentionQuery = queryOptions({
  queryKey: ["fields", "attention"],
  queryFn: async () => unwrap(await api.GET("/app/api/attention")),
  refetchInterval: 15_000,
});
