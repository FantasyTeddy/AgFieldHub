import { useTranslation } from "react-i18next";
import type {
  FieldDetail,
  PartDifference,
  VersionDetail,
} from "../../api/fields.ts";
import { useFormat } from "../../i18n/format.ts";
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

/**
 * How an earlier version differs from the current one, said about the earlier version: "Guidance line “AB 2” is missing". The
 * web API gives the change that led from the earlier version to the current one.
 */
export function useDescribeVersion(
  field: FieldDetail,
  version: VersionDetail,
): (difference: PartDifference) => string {
  const { t } = useTranslation();
  const format = useFormat();
  const partName = usePartName();
  return (difference) => {
    const part = partName(difference);
    switch (difference.change) {
      case "Added":
        return t("fields.compared.missing", { part });
      case "Removed":
        return t("fields.compared.only", { part });
      default:
    }
    if (difference.part === "Name") {
      return t("fields.compared.name", { name: version.state.name });
    }
    const area = format.area(version.area);
    const current = format.area(field.area);
    // The same area as written: the boundary has another shape or place.
    if (difference.part === "Boundary" && area !== current) {
      return t(
        version.area < field.area
          ? "fields.compared.smaller"
          : "fields.compared.larger",
        { area, current },
      );
    }
    return t("fields.compared.different", { part });
  };
}
