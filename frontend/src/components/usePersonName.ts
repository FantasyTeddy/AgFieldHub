import { useTranslation } from "react-i18next";
import type { components } from "../api/schema.ts";

/**
 * What to call the person who did something in the web interface, after "by" (FRM-07): the name, or "a deleted account". The
 * server gives the email address of an account without a name.
 */
export function usePersonName(): (
  person: components["schemas"]["PersonInfo"],
) => string {
  const { t } = useTranslation();
  return (person) => person.name ?? t("name.deletedAccount");
}
