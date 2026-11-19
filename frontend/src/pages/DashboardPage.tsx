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
  IconAlertTriangle,
  IconCopy,
  IconInfoCircle,
  IconMap2,
  IconTractor,
  type Icon,
} from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  dashboardQuery,
  type Activity,
  type Dashboard,
} from "../api/dashboard.ts";
import { fieldsQuery, type Boundary } from "../api/fields.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { FieldShape } from "../components/FieldShape.tsx";
import { Loading } from "../components/Loading.tsx";
import { Page } from "../components/Page.tsx";
import { useFormat, useMinuteTick } from "../i18n/format.ts";
import { NotTheSame } from "./fields/FieldsPage.tsx";
import {
  AgShareGuide,
  AgShareGuideLater,
} from "../components/AgShareGuide.tsx";
import classes from "./DashboardPage.module.css";

/** At most this many fields with notices or attention entries are shown before "Show more". */
const shownEntries = 4;

/** A panel with a heading, for the parts of the dashboard. */
function Panel({
  title,
  action,
  children,
}: {
  title: string;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <Card withBorder padding={0} component="section" aria-label={title}>
      <div className={classes.panelHeader}>
        <Title order={2}>{title}</Title>
        {action}
      </div>
      {children}
    </Card>
  );
}

/** Whether a number needs attention: conflicts in red, things to review in amber, all others neutral. */
type Tone = "alert" | "warn" | "neutral";

/** A number at the top of the dashboard that leads to where it is handled. */
function Tile({
  to,
  label,
  value,
  detail,
  icon: TileIcon,
  color,
  tone,
}: {
  to: string;
  label: string;
  value: number;
  detail?: string;
  icon: Icon;
  color: string;
  tone: Tone;
}) {
  return (
    <Card
      withBorder
      padding="md"
      component={Link}
      to={to}
      className={classes.tile}
    >
      <ThemeIcon
        variant="light"
        color={color}
        size={38}
        radius="sm"
        className={classes.tileIcon}
        aria-hidden
      >
        <TileIcon size={22} />
      </ThemeIcon>
      <Text size="sm" fw={600} c="dimmed" className={classes.tileLabel}>
        {label}
      </Text>
      <Text className={classes.tileValue} data-tone={tone}>
        {value}
      </Text>
      {detail && (
        <Text size="sm" c="dimmed">
          {detail}
        </Text>
      )}
    </Card>
  );
}

/** The numbers: open conflicts, things to review, fields with their area, devices (UI-02). */
function Tiles({ dashboard }: { dashboard: Dashboard }) {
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
    <SimpleGrid cols={{ base: 2, md: 4 }} spacing="md">
      <Tile
        to="/fields?filter=conflicts"
        label={t("dashboard.tiles.conflicts")}
        value={conflicts}
        detail={
          conflicts > 0
            ? t("dashboard.tiles.conflictFields", { count: conflictFields })
            : t("dashboard.tiles.noConflicts")
        }
        icon={IconAlertTriangle}
        color={conflicts > 0 ? "red" : "gray"}
        tone={conflicts > 0 ? "alert" : "neutral"}
      />
      <Tile
        to="#attention"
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
        icon={IconInfoCircle}
        color={notices + attention > 0 ? "orange" : "gray"}
        tone={notices + attention > 0 ? "warn" : "neutral"}
      />
      <Tile
        to="/fields"
        label={t("dashboard.tiles.fields")}
        value={dashboard.fieldCount}
        detail={
          area === undefined
            ? undefined
            : t("dashboard.tiles.area", { area: format.area(area) })
        }
        icon={IconMap2}
        color="field"
        tone="neutral"
      />
      <Tile
        to="/devices"
        label={t("dashboard.tiles.devices")}
        value={dashboard.devices.length}
        detail={
          lastSeen
            ? t("devices.lastSeen", { time: format.relativeTime(lastSeen) })
            : t("dashboard.devices.none")
        }
        icon={IconTractor}
        color="blue"
        tone="neutral"
      />
    </SimpleGrid>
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
      <Panel title={title}>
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
    <Panel title={title}>
      <div id="attention" className={classes.panelBody}>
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
 * arrives, so that its later steps remain visible after the first device was added.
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
      <Card withBorder padding="md">
        <Stack gap="xs">
          <Title order={2}>{t("dashboard.welcome.agShareTitle")}</Title>
          <AgShareGuide />
        </Stack>
      </Card>
    </SimpleGrid>
  );
}

function Overview({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  return (
    <>
      <Tiles dashboard={dashboard} />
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
      <AgShareGuideLater />
    </>
  );
}

/** What is waiting, as a sentence below the title: "3 conflicts and 8 entries are waiting for you." */
function useSummary(dashboard: Dashboard): string {
  const { t, i18n } = useTranslation();
  const conflicts = dashboard.conflicts.length;
  const entries = dashboard.openEntries.reduce(
    (sum, e) => sum + e.notices + e.attentionEntries,
    0,
  );
  const parts = [
    ...(conflicts > 0
      ? [t("dashboard.summary.conflicts", { count: conflicts })]
      : []),
    ...(entries > 0
      ? [t("dashboard.summary.entries", { count: entries })]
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
    count: parts.length === 1 ? conflicts + entries : 2,
    things,
  });
}

function DashboardContent({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const summary = useSummary(dashboard);
  const empty = dashboard.fieldCount === 0;
  return (
    <Page
      title={t("dashboard.title")}
      description={empty ? undefined : summary}
    >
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
  useMinuteTick();
  if (query.isPending) {
    return <Loading />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  return <DashboardContent dashboard={query.data} />;
}
