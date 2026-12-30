import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ensureOk, unwrap } from "./client.ts";
import { useFarmId } from "./farms.ts";
import { fieldQuery } from "./fields.ts";
import type { components } from "./schema.ts";

export type TrashItem = components["schemas"]["TrashItemInfo"];

/** The fields in the trash (DEL-01). */
export function trashQuery(farmId: string) {
  return queryOptions({
    queryKey: ["trash", farmId],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/farms/{farmId}/trash", {
          params: { path: { farmId } },
        }),
      ),
  });
}

/** Moving fields in and out of the trash changes the lists, the field, its conflicts and the trash. */
function useRefresh() {
  const queryClient = useQueryClient();
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ["fields"] }),
      queryClient.invalidateQueries({ queryKey: ["trash"] }),
      queryClient.invalidateQueries({ queryKey: ["conflicts"] }),
    ]);
}

export function useMoveToTrash(fieldId: string) {
  const farmId = useFarmId();
  const refresh = useRefresh();
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.POST("/app/api/farms/{farmId}/fields/{id}/trash", {
          params: { path: { farmId, id: fieldId } },
        }),
      ),
    onSettled: refresh,
  });
}

export function useRestoreFromTrash(fieldId: string) {
  const farmId = useFarmId();
  const refresh = useRefresh();
  return useMutation({
    mutationFn: async () =>
      ensureOk(
        await api.POST(
          "/app/api/farms/{farmId}/fields/{id}/restore-from-trash",
          {
            params: { path: { farmId, id: fieldId } },
          },
        ),
      ),
    onSettled: refresh,
  });
}

/**
 * Removes a field in the trash permanently (DEL-03), if it is still the trash entry the user saw, given by when it was
 * deleted.
 */
export function useDeletePermanently(fieldId: string) {
  const farmId = useFarmId();
  const queryClient = useQueryClient();
  const refresh = useRefresh();
  return useMutation({
    mutationFn: async (trashedAt: string) =>
      ensureOk(
        await api.DELETE("/app/api/farms/{farmId}/fields/{id}", {
          params: { path: { farmId, id: fieldId }, query: { trashedAt } },
        }),
      ),
    // The field is gone: its queries are removed instead of fetched again.
    onSuccess: () => {
      queryClient.removeQueries({
        queryKey: fieldQuery(farmId, fieldId).queryKey,
      });
      return queryClient.invalidateQueries({ queryKey: ["trash"] });
    },
    // Refused because the field was restored meanwhile, or is gone: the pages show the latest state.
    onError: refresh,
  });
}

/** Removes the fields in the trash the user saw (DEL-03). */
export function useEmptyTrash() {
  const farmId = useFarmId();
  const refresh = useRefresh();
  return useMutation({
    mutationFn: async (items: TrashItem[]) =>
      unwrap(
        await api.POST("/app/api/farms/{farmId}/trash/empty", {
          params: { path: { farmId } },
          body: {
            fields: items.map((item) => ({
              id: item.id,
              trashedAt: item.trashedAt,
            })),
          },
        }),
      ),
    onSettled: refresh,
  });
}
