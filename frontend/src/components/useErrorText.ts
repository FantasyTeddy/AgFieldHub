import { useTranslation } from "react-i18next";
import { ApiProblem } from "../api/client.ts";

/**
 * The translated text of a failed request. Every problem code of the web API needs a text in errors.*, so a new code
 * that has no text fails the TypeScript build (LANG-02).
 */
export function useErrorText(): (error: unknown) => string {
  const { t } = useTranslation();
  return (error) =>
    error instanceof ApiProblem
      ? error.code === "TooManyAttempts"
        ? t("errors.TooManyAttempts", { count: error.retryAfterSeconds ?? 1 })
        : t(`errors.${error.code}`)
      : error instanceof TypeError
        ? t("errors.network")
        : t("errors.Unexpected");
}
