import { Anchor, Badge, Button, Text, ThemeIcon } from "@mantine/core";
import { IconPlus, IconTractor } from "@tabler/icons-react";
import { useSuspenseQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { AgShareGuideLater } from "../../components/AgShareGuide.tsx";
import { Link } from "react-router";
import { devicesQuery, type DeviceInfo } from "../../api/devices.ts";
import { Page } from "../../components/Page.tsx";
import { Panel, PanelItem, PanelList } from "../../components/Panel.tsx";
import { useFormat, useMinuteTick } from "../../i18n/format.ts";

/** When the device was last seen, or that it never connected or was revoked (DEV-03). */
export function DeviceStatus({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const format = useFormat();
  if (device.revokedAt) {
    return (
      <Badge color="gray" variant="light">
        {t("devices.revoked")}
      </Badge>
    );
  }
  return (
    <Text size="sm" c="dimmed">
      {device.lastSeenAt
        ? t("devices.lastSeen", {
            time: format.relativeTime(device.lastSeenAt),
          })
        : t("devices.neverSeen")}
    </Text>
  );
}

/** The user's devices with when each was last seen (DEV-01, DEV-03). */
export function DevicesPage() {
  const { t } = useTranslation();
  // Refreshed regularly, so that "last seen" stays current (ADR-0017).
  const { data: devices } = useSuspenseQuery({
    ...devicesQuery,
    refetchInterval: 30_000,
  });
  // A poll with unchanged data does not re-render; this keeps "last seen 2 minutes ago" true.
  useMinuteTick();

  return (
    <Page title={t("devices.title")} description={t("devices.intro")}>
      <div>
        <Button
          component={Link}
          to="/devices/new"
          leftSection={<IconPlus size={18} aria-hidden />}
        >
          {t("devices.add")}
        </Button>
      </div>
      {devices.length === 0 ? (
        <Text>{t("devices.empty")}</Text>
      ) : (
        <Panel>
          <PanelList label={t("devices.title")}>
            {devices.map((device) => (
              <PanelItem
                key={device.id}
                picture={
                  <ThemeIcon
                    variant="light"
                    color={device.revokedAt ? "gray" : "blue"}
                    size={40}
                    radius="sm"
                    aria-hidden
                  >
                    <IconTractor size={22} />
                  </ThemeIcon>
                }
              >
                <Anchor
                  component={Link}
                  to={`/devices/${device.id}`}
                  c="inherit"
                  fw={650}
                >
                  {device.name}
                </Anchor>
                <div>
                  <DeviceStatus device={device} />
                </div>
              </PanelItem>
            ))}
          </PanelList>
        </Panel>
      )}
      <AgShareGuideLater />
    </Page>
  );
}
