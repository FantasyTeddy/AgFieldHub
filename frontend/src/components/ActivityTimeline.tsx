import {
  IconAlertTriangle,
  IconArrowBackUp,
  IconCheck,
  IconFileImport,
  IconTrash,
  IconUpload,
  IconX,
  type Icon,
} from "@tabler/icons-react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { Activity } from "../api/dashboard.ts";
import { useFormat } from "../i18n/format.ts";
import { usePersonName } from "./usePersonName.ts";
import classes from "./ActivityTimeline.module.css";
import { useFarmPath } from "../api/farms.ts";

const signs: Record<Activity["kind"], Icon> = {
  Upload: IconUpload,
  Deletion: IconTrash,
  Restoration: IconArrowBackUp,
  Conflict: IconAlertTriangle,
  VersionRestored: IconArrowBackUp,
  ConflictResolved: IconCheck,
  NoticeConfirmed: IconCheck,
  VariantRestored: IconArrowBackUp,
  AttentionApplied: IconCheck,
  AttentionDismissed: IconX,
  TrashRestored: IconArrowBackUp,
  Import: IconFileImport,
};

/** What happened to the entry's field, and by whom. */
function ActivityText({ activity }: { activity: Activity }) {
  const { t } = useTranslation();
  const number = activity.versionNumber ?? "";
  const personName = usePersonName();
  // Entries without a device are actions of a person in the web interface: the user, or another member (FRM-07).
  const other = activity.person?.isYou === false ? activity.person : null;
  return !activity.deviceId && !other
    ? t(`dashboard.activity.web.${activity.kind}`, { number })
    : t(`dashboard.activity.by.${activity.kind}`, {
        source: other
          ? personName(other)
          : (activity.deviceName ?? t("fields.detail.unknownDevice")),
        number,
      });
}

/**
 * Activity entries joined by a line, each with a sign for what happened; the whole entry leads to its field (UI-02). The
 * sign of a conflict is yellow only while the conflict is open, since yellow means that something needs the user.
 */
export function ActivityTimeline({
  entries,
  isOpen,
}: {
  entries: Activity[];
  isOpen: (conflict: Activity) => boolean;
}) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const format = useFormat();
  return (
    <ul className={classes.timeline}>
      {entries.map((entry, index) => {
        const Sign = signs[entry.kind];
        return (
          <li key={`${entry.time}:${index}`}>
            <span
              className={classes.sign}
              data-open={
                (entry.kind === "Conflict" && isOpen(entry)) || undefined
              }
              aria-hidden
            >
              <Sign size={18} />
            </span>
            {/* An import has one entry for all its fields. */}
            {(entry.fieldCount ?? 1) > 1 ? (
              <Link to={inFarm("/fields")} className={classes.field}>
                {t("import.fields", { count: entry.fieldCount ?? 1 })}
              </Link>
            ) : (
              <Link
                to={inFarm(`/fields/${entry.fieldId}`)}
                className={classes.field}
              >
                {entry.fieldName}
              </Link>
            )}
            <time dateTime={entry.time} title={format.relativeTime(entry.time)}>
              {format.time(entry.time)}
            </time>
            <span className={classes.text}>
              <ActivityText activity={entry} />
            </span>
          </li>
        );
      })}
    </ul>
  );
}
