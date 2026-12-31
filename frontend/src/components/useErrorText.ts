import { useTranslation } from "react-i18next";
import { ApiProblem } from "../api/client.ts";
import { isUnreachable } from "../api/reachability.ts";

/**
 * The translated text of a failed request. Every problem code of the web API needs a text in errors.*, so a new code
 * that has no text fails the TypeScript build (LANG-02).
 */
export function useErrorText(): (error: unknown) => string {
  const { t } = useTranslation();
  return (error) =>
    isUnreachable(error)
      ? t("errors.network")
      : error instanceof ApiProblem
        ? error.code === "TooManyAttempts"
          ? t("errors.TooManyAttempts", { count: error.retryAfterSeconds ?? 1 })
          : error.code === "EmailFailed"
            ? t("errors.EmailFailed", { detail: error.detail ?? "" })
            : error.code === "ImportPartMissing" ||
                error.code === "ImportCoordinateSystem"
              ? t(`errors.${error.code}`, { detail: error.detail ?? "" })
              : t(`errors.${error.code}`)
        : t("errors.Unexpected");
}
