import { Anchor } from "@mantine/core";
import { Trans, useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { Activity } from "../api/dashboard.ts";

/** An activity entry as a sentence, with the field as a link (UI-02). */
export function ActivityText({ activity }: { activity: Activity }) {
  const { t } = useTranslation();
  const device =
    activity.deviceId === null || activity.deviceId === undefined
      ? null
      : (activity.deviceName ?? t("fields.detail.unknownDevice"));
  // Entries without a device are actions of the user in the web interface.
  const key =
    device === null
      ? (`dashboard.activity.web.${activity.kind}` as const)
      : (`dashboard.activity.device.${activity.kind}` as const);
  return (
    <Trans
      i18nKey={key}
      values={{
        field: activity.fieldName,
        device: device ?? "",
        number: activity.versionNumber ?? "",
      }}
      components={{
        field: (
          <Anchor
            component={Link}
            to={`/fields/${activity.fieldId}`}
            inherit
            fw={700}
          />
        ),
      }}
    />
  );
}
