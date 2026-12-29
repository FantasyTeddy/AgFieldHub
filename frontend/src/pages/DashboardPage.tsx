import { Anchor, Button, Stack, Text, Title } from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useMemo, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import {
  dashboardInterval,
  dashboardQuery,
  type Activity,
  type Dashboard,
} from "../api/dashboard.ts";
import { fieldsQuery } from "../api/fields.ts";
import { ActivityText } from "../components/ActivityText.tsx";
import { AgShareGuide } from "../components/AgShareGuide.tsx";
import { DeviceDot } from "../components/DeviceDot.tsx";
import { isRefused } from "../api/reachability.ts";
import { LoadError } from "../components/ErrorText.tsx";
import type { FieldMarker } from "../components/FieldMap.tsx";
import { FieldShape } from "../components/FieldShape.tsx";
import { Loading } from "../components/Loading.tsx";
import { Page } from "../components/Page.tsx";
import list from "../components/PanelList.module.css";
import { useFormat, useMinuteTick } from "../i18n/format.ts";
import { Sheet, StageMap } from "../layout/Stage.tsx";
import { useOverviewLegend } from "./fields/legend.ts";
import { toMapFields } from "./fields/marker.ts";
import { useListFormat, usePartName, useSource } from "./fields/parts.ts";
import classes from "./DashboardPage.module.css";

/** At most this many fields to check are shown before "Show more". */
const shownFields = 4;

/** Something that needs the user: the field, one sentence, and the button that leads to it. */
interface Task {
  key: string;
  fieldId: string;
  fieldName: string;
  marker: FieldMarker;
  text: string;
  to: string;
}

/** Open conflicts first, then changes to check, then possible duplicates (UI-02). */
function useTasks({ conflicts, openEntries, possibleDuplicates }: Dashboard): {
  conflicts: Task[];
  checks: Task[];
} {
  const { t } = useTranslation();
  const source = useSource();
  const partName = usePartName();
  const listOf = useListFormat();
  const byField = new Map<string, Dashboard["conflicts"]>();
  for (const conflict of conflicts) {
    byField.set(conflict.fieldId, [
      ...(byField.get(conflict.fieldId) ?? []),
      conflict,
    ]);
  }
  return {
    conflicts: [...byField.values()].map((ofField) => {
      const [first] = ofField;
      return {
        key: `conflict-${first.fieldId}`,
        fieldId: first.fieldId,
        fieldName: first.fieldName,
        marker: "conflict",
        text:
          ofField.length === 1
            ? t("dashboard.tasks.conflict", {
                first: source(first.other),
                second: source(first.upload),
                parts: listOf(first.parts.map(partName), true),
              })
            : t("nav.openConflicts", { count: ofField.length }),
        // A single conflict leads straight to its choices, several to the field.
        to:
          ofField.length === 1
            ? `/fields/${first.fieldId}/conflicts/${first.conflictId}`
            : `/fields/${first.fieldId}`,
      };
    }),
    checks: [
      ...openEntries.map((entry): Task => {
        const parts = [
          ...(entry.notices > 0
            ? // A replaced change, added lines or a field back from the trash; its page says which.
              [t("dashboard.tasks.toCheck", { count: entry.notices })]
            : []),
          ...(entry.attentionEntries > 0
            ? [
                t("dashboard.tasks.notApplied", {
                  count: entry.attentionEntries,
                }),
              ]
            : []),
        ];
        return {
          key: `entries-${entry.fieldId}`,
          fieldId: entry.fieldId,
          fieldName: entry.fieldName,
          marker: "review",
          text: parts.join(" "),
          to: `/fields/${entry.fieldId}`,
        };
      }),
      ...possibleDuplicates.map((pair): Task => ({
        key: `duplicate-${pair.fieldId}-${pair.otherFieldId}`,
        fieldId: pair.fieldId,
        fieldName: pair.name,
        marker: "duplicate",
        text: t("dashboard.tasks.duplicate", { other: pair.otherName }),
        to: `/fields/${pair.fieldId}`,
      })),
    ],
  };
}

/** What needs the user, each with its button (UI-02). */
function Tasks({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  const fields = useQuery(fieldsQuery).data;
  const { conflicts, checks } = useTasks(dashboard);
  if (conflicts.length + checks.length === 0) {
    return null;
  }
  const hidden = checks.length - shownFields;
  const shown = [
    ...conflicts,
    ...(all ? checks : checks.slice(0, shownFields)),
  ];
  return (
    <section aria-label={t("dashboard.attention.title")} data-tasks>
      <ul className={list.list}>
        {shown.map((task) => (
          <li key={task.key} className={list.row}>
            <FieldShape
              boundary={
                fields?.find((field) => field.id === task.fieldId)?.boundary
              }
              marker={task.marker}
            />
            <Anchor
              component={Link}
              to={`/fields/${task.fieldId}`}
              c="inherit"
              className={list.name}
            >
              {task.fieldName}
            </Anchor>
            <Button
              component={Link}
              to={task.to}
              size="sm"
              variant={task.marker === "conflict" ? "filled" : "default"}
              aria-label={t(
                task.marker === "conflict"
                  ? "dashboard.tasks.chooseFor"
                  : "dashboard.tasks.checkFor",
                { field: task.fieldName },
              )}
            >
              {t(
                task.marker === "conflict"
                  ? "dashboard.tasks.choose"
                  : "dashboard.tasks.check",
              )}
            </Button>
            <Text size="sm" c="dimmed" className={list.text}>
              {task.text}
            </Text>
          </li>
        ))}
      </ul>
      {hidden > 0 && (
        <Button
          variant="subtle"
          size="compact-md"
          onClick={() => setAll(!all)}
          aria-expanded={all}
        >
          {all
            ? t("dashboard.tasks.less")
            : t("dashboard.tasks.more", { count: hidden })}
        </Button>
      )}
    </section>
  );
}

/** The heading: what is waiting, for example "1 conflict, 2 fields to check". */
function useHeading({
  conflicts,
  openEntries,
  possibleDuplicates,
}: Dashboard): string {
  const { t } = useTranslation();
  const toCheck = new Set([
    ...openEntries.map((entry) => entry.fieldId),
    ...possibleDuplicates.map((pair) => pair.fieldId),
  ]).size;
  const parts = [
    ...(conflicts.length > 0
      ? [t("dashboard.heading.conflicts", { count: conflicts.length })]
      : []),
    ...(toCheck > 0
      ? [t("dashboard.heading.toCheck", { count: toCheck })]
      : []),
  ];
  return parts.length === 0 ? t("dashboard.heading.calm") : parts.join(", ");
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section aria-label={title}>
      <Title order={2} className={classes.heading}>
        {title}
      </Title>
      {children}
    </section>
  );
}

/** The devices with when each was last seen (UI-02). */
function DeviceList({ devices }: { devices: Dashboard["devices"] }) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <ul className={classes.devices}>
      {devices.map((device) => (
        <li key={device.id}>
          <DeviceDot connected={Boolean(device.lastSeenAt)} />
          <Anchor
            component={Link}
            to={`/devices/${device.id}`}
            c="inherit"
            className={list.name}
          >
            {device.name}
          </Anchor>
          <Text c="dimmed">
            {device.lastSeenAt
              ? format.relativeTime(device.lastSeenAt)
              : t("devices.neverSeen")}
          </Text>
        </li>
      ))}
    </ul>
  );
}

/** Recent activity, by day (UI-02). */
function RecentActivity({ activity }: { activity: Activity[] }) {
  const { t } = useTranslation();
  const format = useFormat();
  const days: { day: string; entries: Activity[] }[] = [];
  for (const entry of activity) {
    const day = format.day(entry.time);
    const last = days.at(-1);
    if (last?.day === day) {
      last.entries.push(entry);
    } else {
      days.push({ day, entries: [entry] });
    }
  }
  if (days.length === 0) {
    return null;
  }
  return (
    <Section title={t("dashboard.activityTitle")}>
      {days.map(({ day, entries }) => (
        <div key={day} className={classes.day}>
          <Title order={3}>{day}</Title>
          <ul className={classes.activity}>
            {entries.map((entry, index) => (
              <li key={`${entry.time}:${index}`}>
                <time
                  dateTime={entry.time}
                  title={format.relativeTime(entry.time)}
                >
                  {format.time(entry.time)}
                </time>
                <span>
                  <ActivityText activity={entry} />
                </span>
              </li>
            ))}
          </ul>
        </div>
      ))}
    </Section>
  );
}

/**
 * For an account without fields: connect the devices and move from AgShare (UI-02, UI-08). It stays until the first field
 * arrives, so that its later steps remain visible after the first device was added. After that, the guide is on the
 * devices page.
 */
function Welcome({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  return (
    <Page title={t("dashboard.welcome.title")} tabTitle={t("dashboard.title")}>
      <Text>{t("dashboard.welcome.text")}</Text>
      {dashboard.devices.length > 0 && (
        <Section title={t("devices.title")}>
          <DeviceList devices={dashboard.devices} />
        </Section>
      )}
      <div>
        <Button component={Link} to="/devices/new">
          {t("devices.add")}
        </Button>
      </div>
      <Sheet label={t("agShare.title")}>
        <AgShareGuide />
      </Sheet>
    </Page>
  );
}

/** What is waiting, the devices and what happened last, beside the map of all fields (UI-02). */
function Overview({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const format = useFormat();
  const navigate = useNavigate();
  const heading = useHeading(dashboard);
  const fields = useQuery(fieldsQuery).data;
  // Kept between the regular refreshes, so that the map keeps the user's zoom until something changes.
  const mapFields = useMemo(() => toMapFields(fields ?? []), [fields]);
  const legend = useOverviewLegend(mapFields);
  return (
    <Page
      title={heading}
      tabTitle={t("dashboard.title")}
      description={
        <Anchor component={Link} to="/fields" c="inherit" inherit>
          {fields
            ? t("fields.summary", {
                count: dashboard.fieldCount,
                area: format.area(
                  fields.reduce((sum, field) => sum + field.area, 0),
                ),
              })
            : t("fields.count", { count: dashboard.fieldCount })}
        </Anchor>
      }
    >
      <StageMap
        label={t("fields.mapLabel")}
        fields={mapFields}
        onSelect={(id) => void navigate(`/fields/${id}`)}
        legend={legend}
      />
      <div className={classes.sections}>
        <Tasks dashboard={dashboard} />
        <Section title={t("devices.title")}>
          {dashboard.devices.length === 0 ? (
            <Stack gap="xs" align="flex-start">
              <Text>{t("dashboard.noDevices")}</Text>
              <Button component={Link} to="/devices/new" variant="default">
                {t("devices.add")}
              </Button>
            </Stack>
          ) : (
            <DeviceList devices={dashboard.devices} />
          )}
        </Section>
        <RecentActivity activity={dashboard.activity} />
      </div>
    </Page>
  );
}

/** The overview (UI-02). A new account sees how to connect a device and move from AgShare instead. */
export function DashboardPage() {
  const query = useQuery(dashboardQuery);
  // The map, the area and the field shapes come from the field list: it is asked again as often as the dashboard, so
  // that a new field or boundary shows while the page stays open.
  useQuery({ ...fieldsQuery, refetchInterval: dashboardInterval });
  useMinuteTick();
  if (query.isPending) {
    return <Loading />;
  }
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
  }
  return query.data.fieldCount === 0 ? (
    <Welcome dashboard={query.data} />
  ) : (
    <Overview dashboard={query.data} />
  );
}
