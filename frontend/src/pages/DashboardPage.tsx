import { Anchor, Button, Stack, Text, Title } from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useMemo, useState, type ReactNode } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import {
  dashboardInterval,
  dashboardQuery,
  type Activity,
  type Dashboard,
} from "../api/dashboard.ts";
import { fieldsQuery } from "../api/fields.ts";
import { ActivityTimeline } from "../components/ActivityTimeline.tsx";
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
import { useFarmId, useFarmPath, useIsOwner } from "../api/farms.ts";

/** At most this many fields to check are shown before "Show more". */
const shownFields = 4;

/** Something that needs the user: the field, or two that may be the same, one sentence, and the button that leads to it. */
interface Task {
  key: string;
  fieldId: string;
  fieldName: string;
  other?: { id: string; name: string };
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
  const inFarm = useFarmPath();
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
            ? first.other.deviceId
              ? t("dashboard.tasks.conflict", {
                  first: source(first.other),
                  second: source(first.upload),
                  parts: listOf(first.parts.map(partName), true),
                })
              : t("dashboard.tasks.conflictWeb", {
                  device: source(first.upload),
                  parts: listOf(first.parts.map(partName), true),
                })
            : t("nav.openConflicts", { count: ofField.length }),
        // A single conflict leads straight to its choices, several to the field.
        to:
          ofField.length === 1
            ? inFarm(`/fields/${first.fieldId}/conflicts/${first.conflictId}`)
            : inFarm(`/fields/${first.fieldId}`),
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
          to: inFarm(`/fields/${entry.fieldId}`),
        };
      }),
      ...possibleDuplicates.map((pair): Task => ({
        key: `duplicate-${pair.fieldId}-${pair.otherFieldId}`,
        fieldId: pair.fieldId,
        fieldName: pair.name,
        other: { id: pair.otherFieldId, name: pair.otherName },
        marker: "duplicate",
        text: t("dashboard.tasks.duplicate"),
        to: inFarm(`/fields/${pair.fieldId}`),
      })),
    ],
  };
}

/** The name of the field, or of both that may be the same: neither is the main one. Each leads to its page. */
function TaskFields({ task: { fieldId, fieldName, other } }: { task: Task }) {
  const inFarm = useFarmPath();
  const field = (id: string) => (
    <Anchor component={Link} to={inFarm(`/fields/${id}`)} c="inherit" inherit />
  );
  return other ? (
    <Trans
      i18nKey="dashboard.tasks.pair"
      values={{ first: fieldName, second: other.name }}
      components={{ first: field(fieldId), second: field(other.id) }}
    />
  ) : (
    <Anchor
      component={Link}
      to={inFarm(`/fields/${fieldId}`)}
      c="inherit"
      inherit
    >
      {fieldName}
    </Anchor>
  );
}

/** What needs the user, each with its button (UI-02). */
function Tasks({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const [all, setAll] = useState(false);
  const fields = useQuery(fieldsQuery(useFarmId())).data;
  const { conflicts, checks } = useTasks(dashboard);
  if (conflicts.length + checks.length === 0) {
    return null;
  }
  const boundaryOf = (id: string) =>
    fields?.find((field) => field.id === id)?.boundary;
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
              boundary={boundaryOf(task.fieldId)}
              other={task.other && boundaryOf(task.other.id)}
              marker={task.marker}
            />
            <span className={list.name}>
              <TaskFields task={task} />
            </span>
            <Button
              component={Link}
              to={task.to}
              size="sm"
              variant={task.marker === "conflict" ? "filled" : "default"}
              aria-label={t(
                task.marker === "conflict"
                  ? "dashboard.tasks.resolveFor"
                  : "dashboard.tasks.checkFor",
                {
                  field: task.other
                    ? t("bell.duplicate", {
                        first: task.fieldName,
                        second: task.other.name,
                      })
                    : task.fieldName,
                },
              )}
            >
              {t(
                task.marker === "conflict"
                  ? "dashboard.tasks.resolve"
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

/** The heading: what is waiting, for example "1 conflict, 2 to check". */
function useHeading({
  conflicts,
  openEntries,
  possibleDuplicates,
}: Dashboard): string {
  const { t } = useTranslation();
  // As many as the list below has to check.
  const toCheck = openEntries.length + possibleDuplicates.length;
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
  const inFarm = useFarmPath();
  const format = useFormat();
  return (
    <ul className={classes.devices}>
      {devices.map((device) => (
        <li key={device.id}>
          <DeviceDot connected={Boolean(device.lastSeenAt)} />
          <Anchor
            component={Link}
            to={inFarm(`/devices/${device.id}`)}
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
function RecentActivity({ activity, conflicts }: Dashboard) {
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
          <ActivityTimeline
            entries={entries}
            isOpen={(entry) =>
              conflicts.some(
                (conflict) =>
                  conflict.fieldId === entry.fieldId &&
                  conflict.createdAt === entry.time,
              )
            }
          />
        </div>
      ))}
    </Section>
  );
}

/**
 * For an account without fields: connect the devices and move from AgShare (UI-02, UI-08). It stays until the first field
 * arrives, so that its later steps remain visible after the first device was added. After that, the guide is on the
 * devices page. Members cannot add devices, so they only learn why there is nothing yet (FRM-02).
 */
function Welcome({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const isOwner = useIsOwner();
  return (
    <Page
      title={t(isOwner ? "dashboard.welcome.title" : "dashboard.nothing.title")}
      tabTitle={t("dashboard.title")}
    >
      {!isOwner && <StageMap label={t("fields.mapLabel")} legend={[]} />}
      <Text>
        {t(isOwner ? "dashboard.welcome.text" : "dashboard.nothing.text")}
      </Text>
      {dashboard.devices.length > 0 && (
        <Section title={t("devices.title")}>
          <DeviceList devices={dashboard.devices} />
        </Section>
      )}
      {isOwner && (
        <>
          <div>
            <Button component={Link} to={inFarm("/devices/new")}>
              {t("devices.add")}
            </Button>
          </div>
          <Sheet label={t("agShare.title")}>
            <AgShareGuide />
          </Sheet>
        </>
      )}
    </Page>
  );
}

/** What is waiting, the devices and what happened last, beside the map of all fields (UI-02). */
function Overview({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const format = useFormat();
  const navigate = useNavigate();
  const inFarm = useFarmPath();
  const isOwner = useIsOwner();
  const heading = useHeading(dashboard);
  const fields = useQuery(fieldsQuery(useFarmId())).data;
  // Kept between the regular refreshes, so that the map keeps the user's zoom until something changes.
  const mapFields = useMemo(() => toMapFields(fields ?? []), [fields]);
  const legend = useOverviewLegend(mapFields);
  return (
    <Page
      title={heading}
      tabTitle={t("dashboard.title")}
      description={
        <Anchor component={Link} to={inFarm("/fields")} c="inherit" inherit>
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
        onSelect={(id) => void navigate(inFarm(`/fields/${id}`))}
        legend={legend}
      />
      <div className={classes.sections}>
        <Tasks dashboard={dashboard} />
        <Section title={t("devices.title")}>
          {dashboard.devices.length === 0 ? (
            <Stack gap="xs" align="flex-start">
              <Text>{t("dashboard.noDevices")}</Text>
              {isOwner && (
                <Button
                  component={Link}
                  to={inFarm("/devices/new")}
                  variant="default"
                >
                  {t("devices.add")}
                </Button>
              )}
            </Stack>
          ) : (
            <DeviceList devices={dashboard.devices} />
          )}
        </Section>
        <RecentActivity {...dashboard} />
      </div>
    </Page>
  );
}

/** The overview (UI-02). A new account sees how to connect a device and move from AgShare instead. */
export function DashboardPage() {
  const farmId = useFarmId();
  const query = useQuery(dashboardQuery(farmId));
  // The map, the area and the field shapes come from the field list: it is asked again as often as the dashboard, so
  // that a new field or boundary shows while the page stays open.
  useQuery({ ...fieldsQuery(farmId), refetchInterval: dashboardInterval });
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
