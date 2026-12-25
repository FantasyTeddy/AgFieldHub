import {
  queryOptions,
  useMutation,
  useQuery,
  useQueryClient,
} from "@tanstack/react-query";
import { api, ensureOk, unwrap } from "./client.ts";
import { useRequiredAccount } from "./session.ts";
import { textDraftKey } from "./textDrafts.ts";
import type { components } from "./schema.ts";
import { languages, type Language } from "../i18n/i18n.ts";

export type SiteText = components["schemas"]["SiteTextInfo"];
/** Changes to a text by language; null removes one, and one that is left out stays as it is. */
export type TextChanges = Partial<Record<Language, string | null>>;
export type SiteTextKind = components["schemas"]["SiteTextKind"];

/** Which legal pages are filled in, and the welcome text (ACC-10). Readable without login. */
export const siteTextsQuery = queryOptions({
  queryKey: ["siteTexts"],
  queryFn: async () => unwrap(await api.GET("/app/api/site-texts")),
  staleTime: 5 * 60_000,
});

/** Undefined until known: the pages do not wait for it. */
export function useSiteTexts() {
  return useQuery(siteTextsQuery).data;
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
  const { id } = useRequiredAccount();
  return useMutation({
    mutationFn: async (texts: TextChanges) =>
      ensureOk(
        await api.PATCH("/app/api/admin/site-texts/{textKind}", {
          params: { path: { textKind } },
          // An empty text removes the language.
          body: {
            texts: Object.fromEntries(
              Object.entries(texts).map(([language, text]) => [
                language,
                text ?? "",
              ]),
            ),
          },
        }),
      ),
    onSuccess: () => {
      queryClient.removeQueries({ queryKey: textDraftKey(id, textKind) });
      // The overview and the text itself.
      return queryClient.invalidateQueries({ queryKey: ["siteTexts"] });
    },
  });
}

/** The languages a text is written in, in the order of the web interface's languages. */
export function writtenLanguages(info: SiteText | undefined): Language[] {
  return languages.filter((language) => info?.texts[language]);
}

/**
 * The text in the reader's language, or else in the main language of the server, in English, or in the first one it is
 * written in (user's choice, M4), with the language it is written in.
 */
export function textFor(
  info: SiteText | undefined,
  language: string,
): { text: string; language: Language } | null {
  const written = writtenLanguages(info);
  const shown =
    [language, info?.serverLanguage, "en"]
      .map((wanted) => written.find((candidate) => candidate === wanted))
      .find((found) => found !== undefined) ?? written[0];
  const text = shown && info?.texts[shown];
  return shown && text ? { text, language: shown } : null;
}
