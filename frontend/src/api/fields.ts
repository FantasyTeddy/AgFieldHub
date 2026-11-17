import { queryOptions } from "@tanstack/react-query";
import { api, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type FieldListItem = components["schemas"]["FieldListItemInfo"];
export type FieldDetail = components["schemas"]["FieldDetailInfo"];
export type VersionDetail = components["schemas"]["VersionDetailInfo"];
export type FieldState = components["schemas"]["FieldStateInfo"];
export type Boundary = components["schemas"]["BoundaryInfo"];
export type Point = components["schemas"]["PointInfo"];
export type PartDifference = components["schemas"]["PartDifferenceInfo"];
export type VersionInfo = components["schemas"]["VersionInfo"];

export const fieldsQuery = queryOptions({
  queryKey: ["fields"],
  queryFn: async () => unwrap(await api.GET("/app/api/fields")),
});

export function fieldQuery(id: string) {
  return queryOptions({
    queryKey: ["fields", id],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/fields/{id}", { params: { path: { id } } }),
      ),
  });
}

export function versionQuery(fieldId: string, versionId: string) {
  return queryOptions({
    queryKey: ["fields", fieldId, "versions", versionId],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/fields/{id}/versions/{versionId}", {
          params: { path: { id: fieldId, versionId } },
        }),
      ),
  });
}
