import { useTranslation } from "react-i18next";
import type { components } from "../../api/schema.ts";

type PartKind = components["schemas"]["PartKind"];

/** The name of a part, for example "Guidance line “AB 1”"; a line without a name gets a readable label. */
export function usePartName(): (part: {
  part: PartKind;
  lineName?: string | null;
}) => string {
  const { t } = useTranslation();
  return (part) =>
    part.part !== "GuidanceLine"
      ? t(`fields.parts.${part.part}`)
      : part.lineName
        ? t("fields.parts.GuidanceLine", { name: part.lineName })
        : t("fields.parts.GuidanceLineUnnamed");
}

/** Joins names as a list in the user's language, for example "Boundary and Guidance line “AB 1”". */
export function useListFormat(): (items: string[]) => string {
  const { i18n } = useTranslation();
  return (items) =>
    new Intl.ListFormat(i18n.language, { type: "conjunction" }).format(items);
}

/**
 * Says who deleted a field: with a device's name, or with its own sentence for the web interface, as "by Web interface"
 * reads badly (and is wrong in German).
 */
export function useDeletion(): (
  deletion: {
    deviceId?: string | null;
    deviceName?: string | null;
  },
  keys: { device: DeletionKey; web: DeletionKey },
  values: { time: string },
) => string {
  const { t } = useTranslation();
  return (deletion, keys, values) =>
    deletion.deviceId === null || deletion.deviceId === undefined
      ? t(keys.web, values)
      : t(keys.device, {
          ...values,
          source: deletion.deviceName ?? t("fields.detail.unknownDevice"),
        });
}

type DeletionKey =
  | "trash.deleted"
  | "trash.deletedWeb"
  | "trash.inTrash"
  | "trash.inTrashWeb"
  | "fields.detail.restoredFromTrash"
  | "fields.detail.restoredFromTrashWeb";
