import {
  Alert,
  Button,
  Group,
  Loader,
  Stack,
  Text,
  ThemeIcon,
} from "@mantine/core";
import { useSuspenseQuery } from "@tanstack/react-query";
import {
  IconAlertTriangle,
  IconCheck,
  IconClockHour3,
  IconDatabaseExport,
} from "@tabler/icons-react";
import { useTranslation } from "react-i18next";
import {
  aboutQuery,
  backupsQuery,
  useBackUpNow,
  type BackupStatus,
} from "../../api/admin.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Panel } from "../../components/Panel.tsx";
import { useFormat } from "../../i18n/format.ts";
import classes from "./AdminPage.module.css";

function BackupState({ status }: { status: BackupStatus }) {
  const { t } = useTranslation();
  const format = useFormat();
  const last = status.lastBackupAt ? format.dateTime(status.lastBackupAt) : "";
  if (status.running) {
    return (
      <Group component="output" gap="sm" wrap="nowrap">
        <Loader size="sm" />
        <Text fw={600}>{t("admin.backups.running")}</Text>
      </Group>
    );
  }
  const [color, icon, title, help] =
    status.problem === "Failed"
      ? ([
          "red",
          <IconAlertTriangle key="icon" size={18} aria-hidden />,
          t("admin.backups.failed", { count: status.failuresInARow }),
          status.lastBackupAt
            ? t("admin.backups.failedHelp", {
                time: last,
                reason: status.failureReason,
              })
            : t("admin.backups.failedNever", { reason: status.failureReason }),
        ] as const)
      : status.problem === "Old"
        ? ([
            "orange",
            <IconClockHour3 key="icon" size={18} aria-hidden />,
            t("admin.backups.old", { days: status.oldAfterDays }),
            t("admin.backups.oldHelp", { time: last }),
          ] as const)
        : status.lastBackupAt
          ? ([
              "green",
              <IconCheck key="icon" size={18} aria-hidden />,
              t("admin.backups.ok", { time: last }),
              t("admin.backups.okHelp", {
                count: status.kept,
                size: format.bytes(status.totalBytes),
              }),
            ] as const)
          : ([
              "gray",
              <IconClockHour3 key="icon" size={18} aria-hidden />,
              t("admin.backups.none"),
              t("admin.backups.noneHelp"),
            ] as const);
  return (
    <Group gap="sm" wrap="nowrap" align="flex-start">
      <ThemeIcon color={color} variant="light" radius="xl" size="md">
        {icon}
      </ThemeIcon>
      <div>
        <Text fw={600}>{title}</Text>
        <Text size="sm" c="dimmed" className={classes.wrap}>
          {help}
        </Text>
      </div>
    </Group>
  );
}

/** The Backups tab (OPS-03), as in the mockup the user chose. */
export function BackupsTab() {
  const { t } = useTranslation();
  const { data: status } = useSuspenseQuery(backupsQuery);
  const backUp = useBackUpNow();
  return (
    <Panel
      title={t("admin.backups.title")}
      action={
        <Button
          variant="default"
          leftSection={<IconDatabaseExport size={18} aria-hidden />}
          loading={backUp.isPending}
          disabled={status.running}
          onClick={() => backUp.mutate()}
        >
          {t("admin.backups.now")}
        </Button>
      }
    >
      <Stack gap="md" p="md">
        <ErrorAlert error={backUp.error} />
        <BackupState status={status} />
        <dl className={classes.facts}>
          <dt>{t("admin.backups.folder")}</dt>
          <dd className={classes.wrap}>{status.folder}</dd>
          <dt>{t("admin.backups.keptLabel")}</dt>
          <dd>{t("admin.backups.kept")}</dd>
        </dl>
        <Alert variant="light" color="gray">
          {t("admin.backups.copy")}
        </Alert>
      </Stack>
    </Panel>
  );
}

/** The About tab: version and data folder. */
export function AboutTab() {
  const { t } = useTranslation();
  const { data: about } = useSuspenseQuery(aboutQuery);
  return (
    <Panel title={t("admin.about.title")}>
      <dl
        className={classes.facts}
        style={{ padding: "var(--mantine-spacing-md)", margin: 0 }}
      >
        <dt>{t("admin.about.version")}</dt>
        <dd className={classes.wrap}>AgFieldHub {about.version}</dd>
        <dt>{t("admin.about.dataFolder")}</dt>
        <dd className={classes.wrap}>{about.dataFolder}</dd>
      </dl>
    </Panel>
  );
}
