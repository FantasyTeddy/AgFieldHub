import {
  Anchor,
  Button,
  Card,
  Group,
  List,
  SimpleGrid,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import {
  IconAlertTriangle,
  IconCopy,
  IconInfoCircle,
} from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  dashboardQuery,
  type Activity,
  type Dashboard,
} from "../api/dashboard.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { Loading } from "../components/Loading.tsx";
import { Page } from "../components/Page.tsx";
import { useFormat, useMinuteTick } from "../i18n/format.ts";
import { NotTheSame } from "./fields/FieldsPage.tsx";
import {
  AgShareGuide,
  AgShareGuideLater,
} from "../components/AgShareGuide.tsx";

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Stack gap="xs" component="section" aria-label={title}>
      <Title order={2} size="h3">
        {title}
      </Title>
      {children}
    </Stack>
  );
}

/** Open conflicts, notices and attention entries, and possible duplicates, each linking to where it is handled. */
function NeedsAttention({ dashboard }: { dashboard: Dashboard }) {
  const { t } = useTranslation();
  const { conflicts, openEntries, possibleDuplicates } = dashboard;
  if (
    conflicts.length === 0 &&
    openEntries.length === 0 &&
    possibleDuplicates.length === 0
  ) {
    return (
      <Section title={t("dashboard.attention.title")}>
        <Text>{t("dashboard.attention.none")}</Text>
      </Section>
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
  return (
    <Section title={t("dashboard.attention.title")}>
      <List spacing="xs" listStyleType="none" p={0}>
        {[...conflictsByField.values()].map((group) => (
          <List.Item
            key={group[0].fieldId}
            icon={
              <IconAlertTriangle
                aria-hidden
                size={18}
                color="var(--mantine-color-red-filled)"
              />
            }
          >
            <Trans
              i18nKey="dashboard.attention.conflict"
              count={group.length}
              values={{ field: group[0].fieldName }}
              components={{
                field: (
                  <Anchor
                    component={Link}
                    aria-label={t("dashboard.attention.conflictLink", {
                      count: group.length,
                      field: group[0].fieldName,
                    })}
                    to={
                      group.length === 1
                        ? `/fields/${group[0].fieldId}/conflicts/${group[0].conflictId}`
                        : `/fields/${group[0].fieldId}`
                    }
                  />
                ),
              }}
            />
          </List.Item>
        ))}
        {openEntries.map((entries) => (
          <List.Item
            key={entries.fieldId}
            icon={
              <IconInfoCircle
                aria-hidden
                size={18}
                color="var(--mantine-color-blue-filled)"
              />
            }
          >
            <Anchor component={Link} to={`/fields/${entries.fieldId}`}>
              {entries.fieldName}
            </Anchor>
            {": "}
            {[
              ...(entries.notices > 0
                ? [t("dashboard.attention.notices", { count: entries.notices })]
                : []),
              ...(entries.attentionEntries > 0
                ? [
                    t("dashboard.attention.attentionEntries", {
                      count: entries.attentionEntries,
                    }),
                  ]
                : []),
            ].join(", ")}
          </List.Item>
        ))}
        {possibleDuplicates.map((pair) => (
          <List.Item
            key={`${pair.fieldId}:${pair.otherFieldId}`}
            icon={
              <IconCopy
                aria-hidden
                size={18}
                color="var(--mantine-color-orange-filled)"
              />
            }
          >
            <Trans
              i18nKey="dashboard.attention.duplicate"
              values={{ first: pair.name, second: pair.otherName }}
              components={{
                first: (
                  <Anchor component={Link} to={`/fields/${pair.fieldId}`} />
                ),
                second: (
                  <Anchor
                    component={Link}
                    to={`/fields/${pair.otherFieldId}`}
                  />
                ),
              }}
            />{" "}
            <NotTheSame id={pair.fieldId} otherId={pair.otherFieldId} />
          </List.Item>
        ))}
      </List>
    </Section>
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
    <List.Item>
      <Text component="span" size="sm" c="dimmed">
        {format.relativeTime(activity.time)}
        {" · "}
      </Text>
      <Text component="span" size="sm">
        <Trans
          i18nKey={key}
          values={{
            field: activity.fieldName,
            device: device ?? "",
            number: activity.versionNumber ?? "",
          }}
          components={{
            field: (
              <Anchor component={Link} to={`/fields/${activity.fieldId}`} />
            ),
          }}
        />
      </Text>
    </List.Item>
  );
}

/** The devices with when each was last seen. */
function DeviceList({ devices }: { devices: Dashboard["devices"] }) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <List spacing={4} listStyleType="none" p={0}>
      {devices.map((device) => (
        <List.Item key={device.id}>
          <Anchor component={Link} to={`/devices/${device.id}`}>
            {device.name}
          </Anchor>
          <Text component="span" size="sm" c="dimmed">
            {" · "}
            {device.lastSeenAt
              ? t("devices.lastSeen", {
                  time: format.relativeTime(device.lastSeenAt),
                })
              : t("devices.neverSeen")}
          </Text>
        </List.Item>
      ))}
    </List>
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
          <Title order={2} size="h3">
            {t("dashboard.welcome.connectTitle")}
          </Title>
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
          <Title order={2} size="h3">
            {t("dashboard.welcome.agShareTitle")}
          </Title>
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
      <NeedsAttention dashboard={dashboard} />
      <SimpleGrid cols={{ base: 1, sm: 2 }}>
        <Section title={t("dashboard.fields.title")}>
          <Text>
            {t("dashboard.fields.count", { count: dashboard.fieldCount })}
          </Text>
          <Anchor component={Link} to="/fields">
            {t("dashboard.fields.show")}
          </Anchor>
        </Section>
        <Section title={t("dashboard.devices.title")}>
          {dashboard.devices.length === 0 ? (
            <Group gap="xs">
              <Text>{t("dashboard.devices.none")}</Text>
              <Anchor component={Link} to="/devices/new">
                {t("devices.add")}
              </Anchor>
            </Group>
          ) : (
            <DeviceList devices={dashboard.devices} />
          )}
        </Section>
      </SimpleGrid>
      <Section title={t("dashboard.activity.title")}>
        {dashboard.activity.length === 0 ? (
          <Text>{t("dashboard.activity.none")}</Text>
        ) : (
          <List spacing={4} listStyleType="none" p={0}>
            {dashboard.activity.map((activity, index) => (
              <ActivityItem
                key={`${activity.time}:${index}`}
                activity={activity}
              />
            ))}
          </List>
        )}
      </Section>
      <AgShareGuideLater />
    </>
  );
}

/** The dashboard (UI-02). A new account sees how to connect a device and move from AgShare instead. */
export function DashboardPage() {
  const { t } = useTranslation();
  const query = useQuery(dashboardQuery);
  useMinuteTick();
  if (query.isPending) {
    return <Loading />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  const dashboard = query.data;
  return (
    <Page title={t("dashboard.title")}>
      {dashboard.fieldCount === 0 ? (
        <Welcome dashboard={dashboard} />
      ) : (
        <Overview dashboard={dashboard} />
      )}
    </Page>
  );
}
