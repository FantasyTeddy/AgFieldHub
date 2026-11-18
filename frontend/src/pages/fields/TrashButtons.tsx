import { notifications } from "@mantine/notifications";
import { useTranslation } from "react-i18next";
import type { FieldDetail } from "../../api/fields.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";

/** Moves the field to the trash after a confirmation (DEL-01). */
export function MoveToTrashButton({
  field,
  label,
  onConfirm,
}: {
  field: FieldDetail;
  label: string;
  onConfirm: () => Promise<unknown>;
}) {
  const { t } = useTranslation();
  return (
    <ConfirmButton
      label={label}
      title={t("trash.moveTitle", { name: field.state.name })}
      summary={t("trash.moveSummary")}
      highlight={{
        title: t("trash.moveHighlight"),
        text: t("trash.moveHighlightText"),
      }}
      onConfirm={() =>
        onConfirm().then(() =>
          notifications.show({
            color: "green",
            message: t("trash.moved", { name: field.state.name }),
          }),
        )
      }
    />
  );
}

/** Removes a field permanently after a confirmation that says it cannot be undone (DEL-03). */
export function RemoveButton({
  name,
  describedBy,
  onConfirm,
}: {
  name: string;
  describedBy?: string;
  onConfirm: () => Promise<unknown>;
}) {
  const { t } = useTranslation();
  return (
    <ConfirmButton
      size="xs"
      describedBy={describedBy}
      label={t("trash.remove")}
      title={t("trash.removeTitle", { name })}
      summary={t("trash.removeSummary")}
      highlight={{
        title: t("trash.removeWarning"),
        text: t("trash.removeWarningText"),
        warning: true,
      }}
      // The darker red keeps white text readable (NFR-09).
      color="red.9"
      onConfirm={() =>
        onConfirm().then(() =>
          notifications.show({
            color: "green",
            message: t("trash.removed", { name }),
          }),
        )
      }
    />
  );
}
