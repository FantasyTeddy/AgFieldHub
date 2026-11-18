import { useTranslation } from "react-i18next";
import type { PartDifference } from "../../api/fields.ts";

/** A part difference as a sentence fragment, for example "Guidance line “AB 2” added". */
export function useDescribeDifference(): (
  difference: PartDifference,
) => string {
  const { t } = useTranslation();
  return (difference) =>
    t("fields.change", {
      part:
        difference.part !== "GuidanceLine"
          ? t(`fields.parts.${difference.part}`)
          : difference.lineName
            ? t("fields.parts.GuidanceLine", { name: difference.lineName })
            : t("fields.parts.GuidanceLineUnnamed"),
      change: t(`fields.changes.${difference.change}`),
    });
}
