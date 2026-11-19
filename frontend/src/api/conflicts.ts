import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ApiProblem, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type OpenConflict = components["schemas"]["OpenConflictInfo"];
export type FieldConflict = components["schemas"]["FieldConflictInfo"];
export type ConflictVariant = components["schemas"]["ConflictVariantInfo"];
export type ConflictPart = components["schemas"]["ConflictPartInfo"];
export type ConflictChoice = components["schemas"]["ConflictChoice"];

/** The open conflicts of all fields, for the count in the navigation of every page (UI-03). Asked again regularly (ADR-0017). */
export const openConflictsQuery = queryOptions({
  queryKey: ["conflicts"],
  queryFn: async () => unwrap(await api.GET("/app/api/conflicts")),
  refetchInterval: 15_000,
});

/** The open conflicts of a field with both variants (CON-04). Below the field's key, so that field changes refresh it. */
export function fieldConflictsQuery(fieldId: string) {
  return queryOptions({
    queryKey: ["fields", fieldId, "conflicts"],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/fields/{id}/conflicts", {
          params: { path: { id: fieldId } },
        }),
      ),
  });
}

/** A key that identifies a part, for example "GuidanceLine:AB 1". */
export function partKey(part: { part: string; lineName?: string | null }) {
  return `${part.part}:${part.lineName ?? ""}`;
}

/** Resolves a conflict with a choice for each part (CON-05). */
export function useResolveConflict(fieldId: string) {
  const queryClient = useQueryClient();
  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ["fields"] }),
      queryClient.invalidateQueries({ queryKey: ["conflicts"] }),
    ]);
  return useMutation({
    mutationFn: async ({
      conflict,
      currentVersionId,
      choices,
    }: {
      conflict: FieldConflict;
      currentVersionId: string;
      choices: Record<string, ConflictChoice>;
    }) =>
      unwrap(
        await api.POST("/app/api/fields/{id}/conflicts/{conflictId}/resolve", {
          params: { path: { id: fieldId, conflictId: conflict.id } },
          body: {
            currentVersionId,
            choices: conflict.parts.map((part) => {
              const choice = choices[partKey(part)];
              if (choice === undefined) {
                throw new Error(`No choice for ${partKey(part)}.`);
              }
              return { part: part.part, lineName: part.lineName, choice };
            }),
          },
        }),
      ),
    onSuccess: refresh,
    // When the field changed or the conflict was resolved meanwhile, the page shows the new state.
    onError: (error) => {
      if (
        error instanceof ApiProblem &&
        (error.code === "FieldChanged" || error.code === "AlreadyResolved")
      ) {
        return refresh();
      }
      return undefined;
    },
  });
}
