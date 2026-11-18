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

/** Who moved a field to the trash: a device, the web interface, or a device that was removed. */
export function useDeletedBy(): (item: {
  trashedByDeviceId?: string | null;
  trashedByDeviceName?: string | null;
}) => string {
  const { t } = useTranslation();
  return (item) =>
    item.trashedByDeviceId === null || item.trashedByDeviceId === undefined
      ? t("fields.detail.webInterface")
      : (item.trashedByDeviceName ?? t("fields.detail.unknownDevice"));
}
