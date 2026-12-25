import {
  queryOptions,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ensureOk, unwrap } from "./client.ts";
import type { components } from "./schema.ts";

export type SiteText = components["schemas"]["SiteTextInfo"];
export type SiteTextKind = components["schemas"]["SiteTextKind"];

/** Which legal pages are filled in, and the welcome text (ACC-10). Readable without login. */
const overviewQuery = queryOptions({
  queryKey: ["siteTexts"],
  queryFn: async () => unwrap(await api.GET("/app/api/site-texts")),
  staleTime: 5 * 60_000,
});

/** Undefined until known: the pages do not wait for it. */
export function useSiteTexts() {
  return useQuery(overviewQuery).data;
}

export const siteTextQuery = (textKind: SiteTextKind) =>
  queryOptions({
    queryKey: ["siteTexts", textKind],
    queryFn: async () =>
      unwrap(
        await api.GET("/app/api/site-texts/{textKind}", {
          params: { path: { textKind } },
        }),
      ),
  });

export function useSaveSiteText(textKind: SiteTextKind) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (text: SiteText) =>
      ensureOk(
        await api.PUT("/app/api/admin/site-texts/{textKind}", {
          params: { path: { textKind } },
          body: text,
        }),
      ),
    // The overview and the text itself.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["siteTexts"] }),
  });
}

/**
 * The text in the reader's language, or else the one that is filled in (user's choice, M4), with the language it is
 * written in.
 */
export function textFor(
  text: SiteText | undefined,
  language: string,
): { text: string; language: "en" | "de" } | null {
  const en = text?.en ? { text: text.en, language: "en" as const } : null;
  const de = text?.de ? { text: text.de, language: "de" as const } : null;
  return language === "de" ? (de ?? en) : (en ?? de);
}
