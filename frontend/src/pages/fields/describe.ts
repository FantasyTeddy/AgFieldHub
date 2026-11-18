import { useTranslation } from "react-i18next";
import type { PartDifference } from "../../api/fields.ts";
import { usePartName } from "./parts.ts";

/** A part difference as a sentence fragment, for example "Guidance line “AB 2” added". */
export function useDescribeDifference(): (
  difference: PartDifference,
) => string {
  const { t } = useTranslation();
  const partName = usePartName();
  return (difference) =>
    t("fields.change", {
      part: partName(difference),
      change: t(`fields.changes.${difference.change}`),
    });
}
