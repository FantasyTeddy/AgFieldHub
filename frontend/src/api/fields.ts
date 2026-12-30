import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, unwrap } from "./client.ts";
import { useFarmId } from "./farms.ts";
import type { components } from "./schema.ts";

export type FieldListItem = components["schemas"]["FieldListItemInfo"];
export type FieldDetail = components["schemas"]["FieldDetailInfo"];
export type VersionDetail = components["schemas"]["VersionDetailInfo"];
export type FieldState = components["schemas"]["FieldStateInfo"];
export type Boundary = components["schemas"]["BoundaryInfo"];
export type Point = components["schemas"]["PointInfo"];
export type PartDifference = components["schemas"]["PartDifferenceInfo"];
export type VersionInfo = components["schemas"]["VersionInfo"];

export function fieldsQuery(farmId: string) {
  return queryOptions({
    queryKey: ["fields", farmId],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/fields", {
          params: { path: { farmId } },
        }),
      ),
  });
}

export function fieldQuery(farmId: string, id: string) {
  return queryOptions({
    queryKey: ["fields", farmId, id],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/fields/{id}", {
          params: { path: { farmId, id } },
        }),
      ),
  });
}

export function versionQuery(
  farmId: string,
  fieldId: string,
  versionId: string,
) {
  return queryOptions({
    queryKey: ["fields", farmId, fieldId, "versions", versionId],
    queryFn: async () =>
      unwrap(
        await api.GET(
          "/app/api/farms/{farmId}/fields/{id}/versions/{versionId}",
          {
            params: { path: { farmId, id: fieldId, versionId } },
          },
        ),
      ),
  });
}

/** Restores an earlier version as a new version (VER-06). */
export function useRestoreVersion(fieldId: string) {
  const farmId = useFarmId();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (versionId: string) =>
      unwrap(
        await api.POST(
          "/app/api/farms/{farmId}/fields/{id}/versions/{versionId}/restore",
          {
            params: { path: { farmId, id: fieldId, versionId } },
          },
        ),
      ),
    // The field, its versions compared with the current one, and the list all change.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["fields"] }),
  });
}
