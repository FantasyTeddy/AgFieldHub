import { queryOptions } from "@tanstack/react-query";
import { api, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type Dashboard = components["schemas"]["DashboardInfo"];
export type Activity = components["schemas"]["ActivityInfo"];

/**
 * The dashboard (UI-02), asked again regularly (ADR-0017). Its key lies below the fields, so that every change of a field
 * refreshes it at once.
 */
/** How often the dashboard asks again, in milliseconds. */
export const dashboardInterval = 15_000;

export function dashboardQuery(farmId: string) {
  return queryOptions({
    queryKey: ["fields", farmId, "dashboard"],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/dashboard", {
          params: { path: { farmId } },
        }),
      ),
    refetchInterval: dashboardInterval,
  });
}
