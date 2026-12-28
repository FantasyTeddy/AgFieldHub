import { Anchor, Group, Stack, Switch, Text, ThemeIcon } from "@mantine/core";
import {
  IconAlertTriangle,
  IconArrowUp,
  IconCheck,
  IconClockHour3,
} from "@tabler/icons-react";
import { useSuspenseQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import {
  aboutQuery,
  updatesQuery,
  useSetUpdateCheck,
  type UpdateStatus,
} from "../../api/admin.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { useFormat } from "../../i18n/format.ts";
import { WindowSection } from "../../layout/AppWindow.tsx";
import classes from "./Admin.module.css";

/** Where new versions are published. AgFieldHub never updates itself (OPS-06). */
const releases = "https://github.com/FantasyTeddy/AgFieldHub/releases";

function UpdateState({ status }: { status: UpdateStatus }) {
  const { t } = useTranslation();
  const format = useFormat();
  const checked = status.checkedAt
    ? t("admin.updates.checked", { time: format.dateTime(status.checkedAt) })
    : null;
  // A known update matters more than a check that failed after it.
  const [color, icon, title, help] = status.updateAvailable
    ? ([
        "yellow",
        <IconArrowUp key="icon" size={18} aria-hidden />,
        t("admin.updates.available", { version: status.latestVersion }),
        t("admin.updates.availableHelp"),
      ] as const)
    : status.failed
      ? ([
          "yellow",
          <IconAlertTriangle key="icon" size={18} aria-hidden />,
          t("admin.updates.failed"),
          t("admin.updates.failedHelp"),
        ] as const)
      : status.checkedAt
        ? ([
            "green",
            <IconCheck key="icon" size={18} aria-hidden />,
            status.latestVersion
              ? t("admin.updates.current")
              : t("admin.updates.noRelease"),
            null,
          ] as const)
        : ([
            "gray",
            <IconClockHour3 key="icon" size={18} aria-hidden />,
            t("admin.updates.pending"),
            t("admin.updates.pendingHelp"),
          ] as const);
  return (
    <Group gap="sm" wrap="nowrap" align="flex-start">
      <ThemeIcon variant="light" color={color} radius="xl" size="lg">
        {icon}
      </ThemeIcon>
      <Stack gap={2}>
        <Text fw={600}>{title}</Text>
        {help && <Text size="sm">{help}</Text>}
        {status.updateAvailable && (
          <Anchor href={releases} size="sm" target="_blank" rel="noreferrer">
            {t("admin.updates.releases")}
          </Anchor>
        )}
        {checked && (
          <Text size="sm" c="dimmed">
            {checked}
          </Text>
        )}
      </Stack>
    </Group>
  );
}

/** The version of AgFieldHub, whether there is a newer one, and the daily check for it with its switch (OPS-06). */
export function VersionSection() {
  const { t } = useTranslation();
  const { data: about } = useSuspenseQuery(aboutQuery);
  const { data: updates } = useSuspenseQuery(updatesQuery);
  const setUpdateCheck = useSetUpdateCheck();
  return (
    <WindowSection title={t("admin.updates.title")}>
      <Stack gap="md">
        <Text className={classes.wrap}>AgFieldHub {about.version}</Text>
        <ErrorAlert error={setUpdateCheck.error} />
        {updates.enabled && <UpdateState status={updates} />}
        <Switch
          label={t("admin.updates.enable")}
          // Mantine's label contains the description too, which would be read out twice.
          aria-label={t("admin.updates.enable")}
          description={t("admin.updates.enableHelp")}
          checked={updates.enabled}
          disabled={setUpdateCheck.isPending}
          onChange={(event) =>
            setUpdateCheck.mutate(event.currentTarget.checked)
          }
        />
      </Stack>
    </WindowSection>
  );
}
