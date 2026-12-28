import {
  queryOptions,
  useMutation,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ApiProblem, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type FieldEntries = components["schemas"]["FieldEntriesInfo"];
export type Entry = components["schemas"]["EntryInfo"];
export type EntryPart = components["schemas"]["EntryPartInfo"];
export type EntryAction = components["schemas"]["EntryAction"];

/** The open notices and attention entries of a field (CON-06). Below the field's key, so that field changes refresh it. */
export function entriesQuery(fieldId: string) {
  return queryOptions({
    queryKey: ["fields", fieldId, "entries"],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/fields/{id}/entries", {
          params: { path: { id: fieldId } },
        }),
      ),
  });
}

/** The state an entry offers: the replaced variant of a notice, or the upload of an attention entry. */
export function entryStateQuery(fieldId: string, entry: Entry) {
  return queryOptions({
    queryKey: ["fields", fieldId, "entries", entry.receiptId, entry.kind],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/fields/{id}/entries/{receiptId}/{kind}/state", {
          params: {
            path: { id: fieldId, receiptId: entry.receiptId, kind: entry.kind },
          },
        }),
      ),
  });
}

/** Refreshes the field after an action, and also when the action was refused because the page was out of date. */
function useRefresh() {
  const queryClient = useQueryClient();
  // Entries can move a field to the trash, so the trash and the conflict count are refreshed too.
  const refresh = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: ["fields"] }),
      queryClient.invalidateQueries({ queryKey: ["trash"] }),
      queryClient.invalidateQueries({ queryKey: ["conflicts"] }),
    ]);
  return {
    onSuccess: refresh,
    onError: (error: Error) =>
      error instanceof ApiProblem &&
      (error.code === "FieldChanged" || error.code === "AlreadyHandled")
        ? refresh()
        : undefined,
  };
}

/** Confirms, restores, applies or dismisses an entry. */
export function useHandleEntry(fieldId: string) {
  return useMutation({
    mutationFn: async ({
      entry,
      action,
      currentVersionId,
    }: {
      entry: Entry;
      action: EntryAction;
      currentVersionId: string;
    }) =>
      unwrap(
        await api.POST(
          "/app/api/fields/{id}/entries/{receiptId}/{kind}/handle",
          {
            params: {
              path: {
                id: fieldId,
                receiptId: entry.receiptId,
                kind: entry.kind,
              },
            },
            body: { action, currentVersionId },
          },
        ),
      ),
    ...useRefresh(),
  });
}

/** Confirms the notices and dismisses the attention entries the user saw. */
export function useConfirmAll(fieldId: string) {
  return useMutation({
    mutationFn: async (entries: Entry[]) =>
      unwrap(
        await api.POST("/app/api/fields/{id}/entries/confirm-all", {
          params: { path: { id: fieldId } },
          body: {
            entries: entries.map((entry) => ({
              receiptId: entry.receiptId,
              kind: entry.kind,
            })),
          },
        }),
      ),
    ...useRefresh(),
  });
}

/** Identifies an entry: a receipt can have a notice and an attention entry. */
export const entryKey = (entry: Entry) => `${entry.receiptId}:${entry.kind}`;
