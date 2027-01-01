import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useRef } from "react";
import { api, ApiProblem, unwrap } from "./client.ts";
import { useFarmId } from "./farms.ts";
import { fieldsQuery } from "./fields.ts";
import type { components } from "./schema.ts";

export type ImportPreview = components["schemas"]["ImportPreviewInfo"];
export type ImportArea = components["schemas"]["ImportAreaInfo"];
export type ImportFault = components["schemas"]["ImportFaultInfo"];

/** An area to import, and the name of its field. */
export interface ImportChoice {
  row: number;
  part: number;
  name: string;
}

/** The largest file the server reads, in bytes. */
export const maximumFileSize = 10_000_000;

function formOf(file: File, fields?: ImportChoice[]) {
  const form = new FormData();
  form.set("file", file);
  if (fields) {
    form.set("fields", JSON.stringify(fields));
  }
  return form;
}

/** Reads what a file contains. The server stores nothing (IO-07). */
export function useReadFile() {
  const farmId = useFarmId();
  return useMutation({
    mutationFn: async (chosen: File) => {
      if (chosen.size > maximumFileSize) {
        throw new ApiProblem(400, "ImportTooLarge");
      }
      // Kept in memory: the import sends exactly this content again, also if the file is changed or deleted meanwhile.
      const content = await chosen.arrayBuffer().catch(() => {
        throw new ApiProblem(400, "ImportNotReadable");
      });
      const file = new File([content], chosen.name);
      const preview = unwrap(
        await api.POST("/app/api/farms/{farmId}/import/read", {
          params: { path: { farmId } },
          body: { file: file.name },
          bodySerializer: () => formOf(file),
        }),
      );
      return { file, preview };
    },
  });
}

/** Sends the file again, with the areas and names chosen, and creates the fields. Returns how many there are. */
export function useImport(file: File) {
  const farmId = useFarmId();
  const queryClient = useQueryClient();
  /** An attempt without an answer: its fields may be there, or still come. */
  const unsure = useRef<{ fields: ImportChoice[]; before: number } | null>(
    null,
  );
  /** Whether the fields of an attempt without an answer are there. Another attempt would import them twice. */
  const isStored = async ({
    fields,
    before,
  }: NonNullable<typeof unsure.current>) => {
    const now = await queryClient.fetchQuery({
      ...fieldsQuery(farmId),
      staleTime: 0,
      retry: false,
    });
    const names = new Set(now.map(({ name }) => name));
    return (
      now.length >= before + fields.length &&
      fields.every(({ name }) => names.has(name))
    );
  };
  return useMutation({
    mutationFn: async (fields: ImportChoice[]) => {
      // Without the list, it is not known whether to send them again, so this attempt fails too.
      if (unsure.current !== null && (await isStored(unsure.current))) {
        return unsure.current.fields.length;
      }
      const { queryKey } = fieldsQuery(farmId);
      const before = queryClient.getQueryData(queryKey)?.length ?? 0;
      try {
        unwrap(
          await api.POST("/app/api/farms/{farmId}/import", {
            params: { path: { farmId } },
            body: { file: file.name, fields: "" },
            bodySerializer: () => formOf(file, fields),
          }),
        );
      } catch (error) {
        unsure.current = { fields, before };
        if (!(await isStored(unsure.current).catch(() => false))) {
          throw error;
        }
      }
      return fields.length;
    },
    // The list, the overview and possible duplicates change. The page is left at once, without waiting for them.
    onSuccess: () => {
      void queryClient.invalidateQueries();
    },
  });
}
