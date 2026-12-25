import {
  ActionIcon,
  Anchor,
  Indicator,
  Popover,
  Stack,
  Text,
  ThemeIcon,
} from "@mantine/core";
import { IconBell, IconCheck } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useId, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { attentionQuery, type Attention } from "../api/attention.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { Loading } from "../components/Loading.tsx";
import { useFormat } from "../i18n/format.ts";
import classes from "./AttentionBell.module.css";

type Tone = "red" | "amber" | "grey";

interface Item {
  key: string;
  tone: Tone;
  title: string;
  text: string;
  action: string;
  to: string;
}

interface Group {
  label: string;
  items: Item[];
}

/** The entries of the bell, in the groups and order of the mockup the user chose: server, conflicts, reviews, duplicates. */
function useGroups(attention: Attention | undefined): Group[] {
  const { t } = useTranslation();
  const format = useFormat();
  if (!attention) {
    return [];
  }
  const groups: Group[] = [];
  const server: Item[] = [];
  const backups = attention.backups;
  if (backups) {
    server.push({
      key: "backups",
      tone: backups.problem === "Failed" ? "red" : "amber",
      title:
        backups.problem === "Failed"
          ? t("admin.backups.failed", { count: backups.failuresInARow })
          : t("admin.backups.old", { days: backups.oldAfterDays }),
      text: backups.lastBackupAt
        ? t("bell.lastBackup", {
            time: format.dateTime(backups.lastBackupAt),
          })
        : t("bell.noBackup"),
      action: t("bell.backups"),
      to: "/admin?tab=backups",
    });
  }
  if (attention.newVersion) {
    server.push({
      key: "update",
      tone: "amber",
      title: t("admin.updates.available", { version: attention.newVersion }),
      text: t("bell.updateText"),
      action: t("bell.look"),
      to: "/admin?tab=server",
    });
  }
  if (server.length > 0) {
    groups.push({ label: t("bell.server"), items: server });
  }
  // A field with several conflicts leads to the field, one with a single conflict to its resolution, as on the dashboard.
  const byField = new Map<string, Attention["conflicts"]>();
  for (const conflict of attention.conflicts) {
    byField.set(conflict.fieldId, [
      ...(byField.get(conflict.fieldId) ?? []),
      conflict,
    ]);
  }
  if (byField.size > 0) {
    groups.push({
      label: t("bell.conflicts"),
      items: [...byField.values()].map((conflicts) => ({
        key: `conflict-${conflicts[0].fieldId}`,
        tone: "red",
        title: conflicts[0].fieldName,
        text: t("nav.openConflicts", { count: conflicts.length }),
        action: t("bell.resolve"),
        to:
          conflicts.length === 1
            ? `/fields/${conflicts[0].fieldId}/conflicts/${conflicts[0].conflictId}`
            : `/fields/${conflicts[0].fieldId}`,
      })),
    });
  }
  if (attention.openEntries.length > 0) {
    groups.push({
      label: t("bell.toReview"),
      items: attention.openEntries.map((entry) => ({
        key: `entries-${entry.fieldId}`,
        tone: "amber",
        title: entry.fieldName,
        text: [
          ...(entry.notices > 0
            ? [t("dashboard.attention.notices", { count: entry.notices })]
            : []),
          ...(entry.attentionEntries > 0
            ? [
                t("dashboard.attention.attentionEntries", {
                  count: entry.attentionEntries,
                }),
              ]
            : []),
        ].join(", "),
        action: t("bell.review"),
        to: `/fields/${entry.fieldId}`,
      })),
    });
  }
  if (attention.possibleDuplicates.length > 0) {
    groups.push({
      label: t("bell.duplicates"),
      items: attention.possibleDuplicates.map((pair) => ({
        key: `duplicate-${pair.fieldId}-${pair.otherFieldId}`,
        tone: "grey",
        title: t("bell.duplicate", {
          first: pair.name,
          second: pair.otherName,
        }),
        text: t("bell.duplicateText"),
        action: t("bell.look"),
        // Possible duplicates are marked as not the same field on the Fields page (VER-07).
        to: "/fields",
      })),
    });
  }
  return groups;
}

const badgeColor: Record<Tone, string> = {
  red: "red.9",
  amber: "orange.9",
  grey: "gray.7",
};

/**
 * The bell in the header of every page (UI-03, user's choice in M4): it counts what needs attention now and lists it.
 * Nothing is stored and nothing is marked as read; an entry disappears when it is resolved.
 */
export function AttentionBell() {
  const { t } = useTranslation();
  const [opened, setOpened] = useState(false);
  const headingId = useId();
  const { data, error } = useQuery(attentionQuery);
  const groups = useGroups(data);
  const items = groups.flatMap((group) => group.items);
  const count = items.length;
  const tone: Tone = items.some((item) => item.tone === "red")
    ? "red"
    : items.some((item) => item.tone === "amber")
      ? "amber"
      : "grey";
  const close = () => setOpened(false);

  return (
    <Popover
      opened={opened}
      onChange={setOpened}
      position="bottom-end"
      width="min(360px, calc(100vw - 16px))"
      shadow="md"
      trapFocus
      returnFocus
    >
      <Popover.Target>
        <ActionIcon
          variant="subtle"
          size="lg"
          className={classes.target}
          aria-label={
            count === 0 ? t("bell.label") : t("bell.count", { count })
          }
          onClick={() => setOpened((open) => !open)}
        >
          <Indicator
            label={count}
            size={18}
            offset={2}
            color={badgeColor[tone]}
            disabled={count === 0}
            className={classes.indicator}
          >
            <IconBell size={22} aria-hidden />
          </Indicator>
        </ActionIcon>
      </Popover.Target>
      <Popover.Dropdown p={0} aria-labelledby={headingId}>
        <div className={classes.head}>
          <Text component="h2" id={headingId} fw={700} size="md" m={0}>
            {t("bell.label")}
          </Text>
          <Anchor
            component={Link}
            to="/"
            size="sm"
            onClick={close}
            style={{ whiteSpace: "nowrap" }}
          >
            {t("bell.showAll")}
          </Anchor>
        </div>
        {data === undefined ? (
          // Not known yet, or the server could not be asked: never "nothing needs attention" then.
          <div className={classes.error}>
            {error ? <ErrorAlert error={error} /> : <Loading />}
          </div>
        ) : count === 0 ? (
          <Stack align="center" gap="xs" p="lg">
            <ThemeIcon color="green" variant="light" radius="xl" size="lg">
              <IconCheck size={20} aria-hidden />
            </ThemeIcon>
            <Text size="sm">{t("bell.nothing")}</Text>
          </Stack>
        ) : (
          <div className={classes.list}>
            {groups.map((group) => (
              <section key={group.label} aria-label={group.label}>
                <Text className={classes.group}>{group.label}</Text>
                <ul className={classes.items}>
                  {group.items.map((item) => (
                    <li key={item.key}>
                      <BellItem item={item} onOpen={close} />
                    </li>
                  ))}
                </ul>
              </section>
            ))}
          </div>
        )}
      </Popover.Dropdown>
    </Popover>
  );
}

function BellItem({
  item,
  onOpen,
}: {
  item: Item;
  onOpen: () => void;
}): ReactNode {
  return (
    <Link
      to={item.to}
      className={classes.item}
      data-tone={item.tone}
      onClick={onOpen}
    >
      <span className={classes.text}>
        <span className={classes.title}>{item.title}</span>
        <span className={classes.subtitle}>{item.text}</span>
      </span>
      <span className={classes.action}>{item.action}</span>
    </Link>
  );
}
