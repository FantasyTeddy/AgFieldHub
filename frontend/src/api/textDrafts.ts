import type { SiteTextKind } from "./siteTexts.ts";

/**
 * Where an admin's text that is not saved yet is kept (ACC-10): among the queries, but never fetched. It outlives the
 * editor's page, and a session that ends meanwhile if the same user logs in again.
 */
export const textDraftsKey = "textDraft";

export const textDraftKey = (accountId: string, kind: SiteTextKind) => [
  textDraftsKey,
  accountId,
  kind,
];
