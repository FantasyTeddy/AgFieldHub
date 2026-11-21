import {
  Anchor,
  Button,
  Card,
  Grid,
  SimpleGrid,
  Stack,
  Text,
  ThemeIcon,
  Title,
  UnstyledButton,
} from "@mantine/core";
import {
  IconArrowRight,
  IconCopy,
  IconInfoCircle,
  type Icon,
} from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useMemo, useState, type MouseEvent, type ReactNode } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import {
  dashboardInterval,
  dashboardQuery,
  type Activity,
  type Dashboard,
} from "../api/dashboard.ts";
import { fieldsQuery, type Boundary } from "../api/fields.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { FieldMap, type MapField } from "../components/FieldMap.tsx";
import { FieldShape } from "../components/FieldShape.tsx";
import { mapColors } from "../components/mapColors.ts";
import { MapLegend } from "../components/MapLegend.tsx";
import { Loading } from "../components/Loading.tsx";
import { Page } from "../components/Page.tsx";
import { Panel } from "../components/Panel.tsx";
import { useFormat, useMinuteTick } from "../i18n/format.ts";
import { NotTheSame } from "./fields/FieldsPage.tsx";
import { AgShareCard } from "../components/AgShareGuide.tsx";
import classes from "./DashboardPage.module.css";

/** At most this many fields with notices or attention entries are shown before "Show more". */
const shownEntries = 4;

/** Whether a number needs attention: conflicts in red, things to review in amber, all others neutral. */
type Tone = "alert" | "warn" | "neutral";

/**
 * Leads to "Needs your attention" on this page: scrolls to it and moves the focus there. The router does not scroll to an
 * anchor by itself.
 */
function showAttention(event: MouseEvent) {
  const target = document.getElementById("attention");
  if (target === null) {
    return;
  }
  event.preventDefault();
  target.scrollIntoView({ block: "start" });
  target.focus({ preventScroll: true });
}

/** A number in the status panel that leads to where it is handled. */
function Stat({
  to,
  label,
  value,
  detail,
  tone,
  onClick,
}: {
  to: string;
  label: string;
  value: number;
  detail?: string;
  tone: Tone;
  onClick?: (event: MouseEvent) => void;
}) {
  return (
    <Link to={to} className={classes.stat} onClick={onClick}>
      <Text size="sm" fw={600} c="dimmed">
        {label}
      </Text>
      <Text className={classes.statValue} data-tone={tone}>
        {value}
      </Text>
      {detail && (
        <Text size="xs" c="dimmed">
          {detail}
        </Text>
      )}
    </Link>
  );
}

/** The numbers: open conflicts, things to review, fields with their area, devices (UI-02). */
function Stats({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const format = useFormat();
  // The field list has the areas; it is the list the field page shows too, so it is usually cached already.
  const fields = useQuery(fieldsQuery).data;
  const conflicts = dashboard.conflicts.length;
  const conflictFields = new Set(dashboard.conflicts.map((c) => c.fieldId))
    .size;
  const notices = dashboard.openEntries.reduce((sum, e) => sum + e.notices, 0);
  const attention = dashboard.openEntries.reduce(
    (sum, e) => sum + e.attentionEntries,
    0,
  );
  const area = fields?.reduce((sum, field) => sum + field.area, 0);
  const lastSeen = dashboard.devices
    .map((device) => device.lastSeenAt)
    .filter((time): time is string => typeof time === "string")
    .sort()
    .at(-1);
  return (
    <div className={classes.stats}>
      <Stat
        to="/fields?filter=conflicts"
        label={t("dashboard.tiles.conflicts")}
        value={conflicts}
        detail={
          conflicts > 0
            ? t("dashboard.tiles.conflictFields", { count: conflictFields })
            : t("dashboard.tiles.noConflicts")
        }
        tone={conflicts > 0 ? "alert" : "neutral"}
      />
      <Stat
        to="#attention"
        onClick={showAttention}
        label={t("dashboard.tiles.review")}
        value={notices + attention}
        detail={
          notices + attention > 0
            ? [
                ...(notices > 0
                  ? [t("dashboard.attention.notices", { count: notices })]
                  : []),
                ...(attention > 0
                  ? [
                      t("dashboard.attention.attentionEntries", {
                        count: attention,
                      }),
                    ]
                  : []),
              ].join(", ")
            : t("dashboard.tiles.nothingToReview")
        }
        tone={notices + attention > 0 ? "warn" : "neutral"}
      />
      <Stat
        to="/fields"
        label={t("dashboard.tiles.fields")}
        value={dashboard.fieldCount}
        detail={
          area === undefined
            ? undefined
            : t("dashboard.tiles.area", { area: format.area(area) })
        }
        tone="neutral"
      />
      <Stat
        to="/devices"
        label={t("dashboard.tiles.devices")}
        value={dashboard.devices.length}
        detail={
          lastSeen
            ? t("devices.lastSeen", { time: format.relativeTime(lastSeen) })
            : t("dashboard.devices.none")
        }
        tone="neutral"
      />
    </div>
  );
}

/** The most urgent thing in words, with the button that leads to it, and the numbers (UI-02). */
function Status({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const summary = useSummary(dashboard);
  const { conflicts, openEntries, possibleDuplicates } = dashboard;
  // Possible duplicates are reviewed too; only when nothing at all is waiting is everything up to date.
  const state =
    conflicts.length > 0
      ? "conflict"
      : openEntries.length > 0 || possibleDuplicates.length > 0
        ? "review"
        : "calm";
  return (
    <div className={classes.status}>
      <Text className={classes.eyebrow} data-state={state}>
        {t(`dashboard.status.${state}`)}
      </Text>
      <Title order={2} className={classes.headline}>
        {summary}
      </Title>
      <div>
        {state === "conflict" ? (
          <Button
            component={Link}
            // A single conflict leads straight to its resolution, several to the fields in conflict.
            to={
              conflicts.length === 1
                ? `/fields/${conflicts[0].fieldId}/conflicts/${conflicts[0].conflictId}`
                : "/fields?filter=conflicts"
            }
            rightSection={<IconArrowRight size={16} aria-hidden />}
          >
            {t("dashboard.status.resolve", { count: conflicts.length })}
          </Button>
        ) : state === "review" && openEntries.length > 0 ? (
          <Button component={Link} to="/fields?filter=review" variant="default">
            {t("dashboard.status.reviewAll")}
          </Button>
        ) : state === "review" ? (
          <Button
            component={Link}
            to="/fields?filter=duplicates"
            variant="default"
          >
            {t("dashboard.status.duplicates")}
          </Button>
        ) : (
          <Button component={Link} to="/fields" variant="default">
            {t("dashboard.status.openFields")}
          </Button>
        )}
      </div>
      <Stats dashboard={dashboard} />
    </div>
  );
}

/**
 * The farm at a glance: all fields on the map, those in conflict in red and those with entries to review in blue, next
 * to what is waiting (UI-02). Without any boundary there is no map.
 */
function Farm({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const fields = useQuery(fieldsQuery).data;
  const { conflicts, openEntries } = dashboard;
  // Kept between the regular refreshes, so that the map keeps the user's zoom until something changes.
  const mapFields = useMemo<MapField[]>(() => {
    const inConflict = new Set(conflicts.map((conflict) => conflict.fieldId));
    const toReview = new Set(openEntries.map((entry) => entry.fieldId));
    return (fields ?? [])
      .filter((field) => field.boundary)
      .map((field) => ({
        id: field.id,
        name: field.name,
        boundary: field.boundary,
        // An open conflict matters more than entries to review.
        marker: inConflict.has(field.id)
          ? "conflict"
          : toReview.has(field.id)
            ? "review"
            : undefined,
      }));
  }, [fields, conflicts, openEntries]);
  return (
    <Card
      withBorder
      padding={0}
      className={classes.farm}
      data-map={mapFields.length > 0 || undefined}
    >
      {mapFields.length > 0 && (
        <div className={classes.farmMap}>
          <FieldMap
            label={t("fields.mapLabel")}
            height={340}
            fields={mapFields}
            onSelect={(id) => void navigate(`/fields/${id}`)}
            passive
          />
          <div className={classes.farmLegend}>
            <MapLegend
              items={[
                { color: mapColors.field, label: t("fields.legend.field") },
                {
                  color: mapColors.conflict,
                  label: t("fields.legend.conflict"),
                },
                {
                  color: mapColors.review,
                  label: t("fields.legend.review"),
                },
              ]}
            />
          </div>
        </div>
      )}
      <Status dashboard={dashboard} />
    </Card>
  );
}

/** One thing to do: a picture, what it is about, and the button that leads to it. */
function Row({
  picture,
  title,
  text,
  action,
  conflict = false,
}: {
  picture: ReactNode;
  title: ReactNode;
  text: ReactNode;
  action: ReactNode;
  conflict?: boolean;
}) {
  return (
    <li className={classes.row} data-conflict={conflict || undefined}>
      {picture}
      <div className={classes.rowText}>
        <Text fw={650}>{title}</Text>
        <Text size="sm" c="dimmed">
          {text}
        </Text>
      </div>
      <div className={classes.rowAction}>{action}</div>
    </li>
  );
}

function RowGroup({ label, children }: { label: string; children: ReactNode }) {
  return (
    <>
      <Text component="h3" className={classes.groupLabel}>
        {label}
      </Text>
      <ul className={classes.rows}>{children}</ul>
    </>
  );
}

function KindIcon({ icon: Glyph, color }: { icon: Icon; color: string }) {
  return (
    <ThemeIcon variant="light" color={color} size={40} radius="sm" aria-hidden>
      <Glyph size={22} />
    </ThemeIcon>
  );
}

/** Open conflicts first, then notices and attention entries, then possible duplicates, each with its action (UI-02). */
function NeedsAttention({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const [allEntries, setAllEntries] = useState(false);
  const fields = useQuery(fieldsQuery).data;
  const boundaries = new Map<string, Boundary | null>(
    (fields ?? []).map((field) => [field.id, field.boundary]),
  );
  const { conflicts, openEntries, possibleDuplicates } = dashboard;
  const title = t("dashboard.attention.title");
  if (
    conflicts.length === 0 &&
    openEntries.length === 0 &&
    possibleDuplicates.length === 0
  ) {
    return (
      <Panel title={title} id="attention">
        <Text p="md">{t("dashboard.attention.nothing")}</Text>
      </Panel>
    );
  }
  // A field with several conflicts leads to the field, one with a single conflict to its resolution.
  const conflictsByField = new Map<string, typeof conflicts>();
  for (const conflict of conflicts) {
    conflictsByField.set(conflict.fieldId, [
      ...(conflictsByField.get(conflict.fieldId) ?? []),
      conflict,
    ]);
  }
  const entries = allEntries ? openEntries : openEntries.slice(0, shownEntries);
  const hidden = openEntries.length - entries.length;
  return (
    <Panel title={title} id="attention">
      <div className={classes.panelBody}>
        {conflictsByField.size > 0 && (
          <RowGroup label={t("dashboard.attention.conflicts")}>
            {[...conflictsByField.values()].map((group) => (
              <Row
                key={group[0].fieldId}
                conflict
                picture={
                  <FieldShape
                    boundary={boundaries.get(group[0].fieldId)}
                    conflict
                  />
                }
                title={
                  <Anchor
                    component={Link}
                    to={`/fields/${group[0].fieldId}`}
                    c="inherit"
                    fw={650}
                  >
                    {group[0].fieldName}
                  </Anchor>
                }
                text={t("dashboard.attention.conflictText", {
                  count: group.length,
                })}
                action={
                  <Button
                    component={Link}
                    to={
                      group.length === 1
                        ? `/fields/${group[0].fieldId}/conflicts/${group[0].conflictId}`
                        : `/fields/${group[0].fieldId}`
                    }
                    aria-label={t("dashboard.attention.conflictLink", {
                      count: group.length,
                      field: group[0].fieldName,
                    })}
                  >
                    {t("dashboard.attention.resolve")}
                  </Button>
                }
              />
            ))}
          </RowGroup>
        )}
        {openEntries.length > 0 && (
          <RowGroup label={t("dashboard.attention.toReview")}>
            {entries.map((entry) => (
              <Row
                key={entry.fieldId}
                picture={<KindIcon icon={IconInfoCircle} color="blue" />}
                title={
                  <Anchor
                    component={Link}
                    to={`/fields/${entry.fieldId}`}
                    c="inherit"
                    fw={650}
                  >
                    {entry.fieldName}
                  </Anchor>
                }
                text={[
                  ...(entry.notices > 0
                    ? [
                        t("dashboard.attention.notices", {
                          count: entry.notices,
                        }),
                      ]
                    : []),
                  ...(entry.attentionEntries > 0
                    ? [
                        t("dashboard.attention.attentionEntries", {
                          count: entry.attentionEntries,
                        }),
                      ]
                    : []),
                ].join(", ")}
                action={
                  <Button
                    component={Link}
                    to={`/fields/${entry.fieldId}`}
                    variant="default"
                    aria-label={t("dashboard.attention.reviewLink", {
                      field: entry.fieldName,
                    })}
                  >
                    {t("dashboard.attention.review")}
                  </Button>
                }
              />
            ))}
          </RowGroup>
        )}
        {(hidden > 0 || allEntries) && (
          <UnstyledButton
            className={classes.more}
            onClick={() => setAllEntries(!allEntries)}
            aria-expanded={allEntries}
          >
            {allEntries
              ? t("dashboard.attention.less")
              : t("dashboard.attention.more", { count: hidden })}
          </UnstyledButton>
        )}
        {possibleDuplicates.length > 0 && (
          <RowGroup label={t("dashboard.attention.duplicates")}>
            {possibleDuplicates.map((pair) => (
              <Row
                key={`${pair.fieldId}:${pair.otherFieldId}`}
                picture={<KindIcon icon={IconCopy} color="orange" />}
                title={
                  <Trans
                    i18nKey="dashboard.attention.duplicate"
                    values={{ first: pair.name, second: pair.otherName }}
                    components={{
                      first: (
                        <Anchor
                          component={Link}
                          to={`/fields/${pair.fieldId}`}
                          c="inherit"
                          fw={650}
                        />
                      ),
                      second: (
                        <Anchor
                          component={Link}
                          to={`/fields/${pair.otherFieldId}`}
                          c="inherit"
                          fw={650}
                        />
                      ),
                    }}
                  />
                }
                text={t("dashboard.attention.duplicateText")}
                action={
                  <NotTheSame id={pair.fieldId} otherId={pair.otherFieldId} />
                }
              />
            ))}
          </RowGroup>
        )}
      </div>
    </Panel>
  );
}

/** One activity entry as a sentence, with the field as a link. */
function ActivityItem({ activity }: { activity: Activity }) {
  const { t } = useTranslation();
  const format = useFormat();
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
    <li className={classes.activity}>
      <Text
        component="time"
        dateTime={activity.time}
        size="sm"
        c="dimmed"
        title={format.relativeTime(activity.time)}
      >
        {format.time(activity.time)}
      </Text>
      <Text size="sm">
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
                fw={600}
              />
            ),
          }}
        />
      </Text>
    </li>
  );
}

/** Recent activity, by day (UI-02). */
function ActivityPanel({ activity }: { activity: Activity[] }) {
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
  return (
    <Panel title={t("dashboard.activity.title")}>
      {activity.length === 0 ? (
        <Text p="md">{t("dashboard.activity.none")}</Text>
      ) : (
        <div className={classes.panelBody}>
          {days.map(({ day, entries }) => (
            <div key={day}>
              <Text component="h3" className={classes.groupLabel}>
                {day}
              </Text>
              <ul className={classes.activityList}>
                {entries.map((entry, index) => (
                  <ActivityItem
                    key={`${entry.time}:${index}`}
                    activity={entry}
                  />
                ))}
              </ul>
            </div>
          ))}
        </div>
      )}
    </Panel>
  );
}

/** The devices with when each was last seen. */
function DeviceList({ devices }: { devices: Dashboard["devices"] }) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <ul className={classes.rows}>
      {devices.map((device) => (
        <li key={device.id} className={classes.deviceRow}>
          <span
            className={classes.dot}
            data-seen={device.lastSeenAt ? true : undefined}
            aria-hidden
          />
          <div>
            <Anchor
              component={Link}
              to={`/devices/${device.id}`}
              c="inherit"
              fw={650}
            >
              {device.name}
            </Anchor>
            <Text size="sm" c="dimmed">
              {device.lastSeenAt
                ? t("devices.lastSeen", {
                    time: format.relativeTime(device.lastSeenAt),
                  })
                : t("devices.neverSeen")}
            </Text>
          </div>
        </li>
      ))}
    </ul>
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
    <SimpleGrid cols={{ base: 1, md: 2 }}>
      <Card withBorder padding="md">
        <Stack gap="xs" align="flex-start">
          <Title order={2}>{t("dashboard.welcome.connectTitle")}</Title>
          <Text>{t("dashboard.welcome.connectText")}</Text>
          {dashboard.devices.length > 0 && (
            <DeviceList devices={dashboard.devices} />
          )}
          <Button component={Link} to="/devices/new">
            {t("devices.add")}
          </Button>
        </Stack>
      </Card>
      <AgShareCard />
    </SimpleGrid>
  );
}

function Overview({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  return (
    <>
      <Farm dashboard={dashboard} />
      <Grid gap="lg">
        <Grid.Col span={{ base: 12, md: 7 }}>
          <NeedsAttention dashboard={dashboard} />
        </Grid.Col>
        <Grid.Col span={{ base: 12, md: 5 }}>
          <Stack gap="lg">
            <Panel
              title={t("dashboard.devices.title")}
              action={
                <Anchor component={Link} to="/devices" size="sm" fw={600}>
                  {t("dashboard.devices.all")}
                </Anchor>
              }
            >
              {dashboard.devices.length === 0 ? (
                <Stack gap="xs" p="md" align="flex-start">
                  <Text>{t("dashboard.devices.none")}</Text>
                  <Button component={Link} to="/devices/new" variant="default">
                    {t("devices.add")}
                  </Button>
                </Stack>
              ) : (
                <DeviceList devices={dashboard.devices} />
              )}
            </Panel>
            <ActivityPanel activity={dashboard.activity} />
          </Stack>
        </Grid.Col>
      </Grid>
    </>
  );
}

/** What is waiting, as a sentence: "3 conflicts and 8 entries are waiting for you." */
function useSummary(dashboard: Dashboard): string {
  const { t, i18n } = useTranslation();
  const conflicts = dashboard.conflicts.length;
  const entries = dashboard.openEntries.reduce(
    (sum, e) => sum + e.notices + e.attentionEntries,
    0,
  );
  const duplicates = dashboard.possibleDuplicates.length;
  const parts = [
    ...(conflicts > 0
      ? [t("dashboard.summary.conflicts", { count: conflicts })]
      : []),
    ...(entries > 0
      ? [t("dashboard.summary.entries", { count: entries })]
      : []),
    ...(duplicates > 0
      ? [t("dashboard.summary.duplicates", { count: duplicates })]
      : []),
  ];
  if (parts.length === 0) {
    return t("dashboard.attention.none");
  }
  const things = new Intl.ListFormat(i18n.language, {
    type: "conjunction",
  }).format(parts);
  // A single thing takes the singular verb ("1 conflict is waiting"), several the plural.
  return t("dashboard.summary.waiting", {
    count: parts.length === 1 ? conflicts + entries + duplicates : 2,
    things,
  });
}

function DashboardContent({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const empty = dashboard.fieldCount === 0;
  return (
    <Page title={t("dashboard.title")}>
      {empty ? (
        <Welcome dashboard={dashboard} />
      ) : (
        <Overview dashboard={dashboard} />
      )}
    </Page>
  );
}

/** The dashboard (UI-02). A new account sees how to connect a device and move from AgShare instead. */
export function DashboardPage() {
  const query = useQuery(dashboardQuery);
  // The map, the area and the field shapes come from the field list: it is asked again as often as the dashboard, so
  // that a new field or boundary shows while the page stays open.
  useQuery({ ...fieldsQuery, refetchInterval: dashboardInterval });
  useMinuteTick();
  if (query.isPending) {
    return <Loading />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  return <DashboardContent dashboard={query.data} />;
}
