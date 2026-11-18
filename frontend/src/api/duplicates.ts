import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api, ensureOk } from "./client.ts";

/** Marks two fields as not the same field (VER-07); they are shown again only if one of them changes. */
export function useDismissDuplicate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ id, otherId }: { id: string; otherId: string }) =>
      ensureOk(
        await api.POST("/app/api/fields/{id}/duplicates/{otherId}/dismiss", {
          params: { path: { id, otherId } },
        }),
      ),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["fields"] }),
  });
}
