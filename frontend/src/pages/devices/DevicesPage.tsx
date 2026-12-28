import {
  Badge,
  Button,
  Card,
  Grid,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from "@mantine/core";
import { IconChevronDown, IconPlus, IconTractor } from "@tabler/icons-react";
import { useQuery, useSuspenseQuery } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useParams } from "react-router";
import { devicesQuery, type DeviceInfo } from "../../api/devices.ts";
import { fieldsQuery } from "../../api/fields.ts";
import { AgShareFold } from "../../components/AgShareGuide.tsx";
import { Page } from "../../components/Page.tsx";
import { Panel } from "../../components/Panel.tsx";
import { useFormat, useMinuteTick } from "../../i18n/format.ts";
import { DeviceDetails } from "./DeviceDetails.tsx";
import { ServerAddress } from "./NewDevicePage.tsx";
import classes from "./DevicesPage.module.css";

/**
 * A device as a row that opens in place: its name and when it was last seen (DEV-03), and below them, when open, what
 * can be done with it.
 */
function DeviceRow({
  device,
  open,
  locked,
  onToggle,
  onKeyShown,
}: {
  device: DeviceInfo;
  open: boolean;
  /** A new key is shown in some row: until the user is done with it, no row opens or closes. */
  locked: boolean;
  onToggle: () => void;
  onKeyShown: (shown: boolean) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const bodyId = useId();
  return (
    <li className={classes.device}>
      <h2 className={classes.heading}>
        <button
          type="button"
          className={classes.toggle}
          aria-expanded={open}
          aria-controls={open ? bodyId : undefined}
          disabled={locked}
          onClick={onToggle}
        >
          <ThemeIcon
            variant="light"
            color={device.revokedAt ? "gray" : "green"}
            size={40}
            radius="sm"
            component="span"
            aria-hidden
          >
            <IconTractor size={22} />
          </ThemeIcon>
          <span className={classes.labels}>
            <span className={classes.name}>{device.name}</span>
            {!device.revokedAt && (
              <span className={classes.status}>
                {device.lastSeenAt
                  ? t("devices.lastSeen", {
                      time: format.relativeTime(device.lastSeenAt),
                    })
                  : t("devices.neverSeen")}
              </span>
            )}
          </span>
          {device.revokedAt && (
            <Badge color="gray" variant="light" component="span">
              {t("devices.revoked")}
            </Badge>
          )}
          <IconChevronDown size={18} aria-hidden className={classes.chevron} />
        </button>
      </h2>
      {open && (
        <div id={bodyId} className={classes.body}>
          <DeviceDetails device={device} onKeyShown={onKeyShown} />
        </div>
      )}
    </li>
  );
}

/**
 * The user's devices (DEV-01, DEV-03). A device opens inside the list; its address, /devices/<id>, shows the list with
 * that device open. Beside the list: the server address, which is the same for every device. Below both, folded: the
 * guide for moving from AgShare (UI-08).
 */
export function DevicesPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { id } = useParams();
  // Refreshed regularly, so that "last seen" stays current (ADR-0017).
  const { data: devices } = useSuspenseQuery({
    ...devicesQuery,
    refetchInterval: 30_000,
  });
  // A poll with unchanged data does not re-render; this keeps "last seen 2 minutes ago" true.
  useMinuteTick();
  const [keyShown, setKeyShown] = useState(false);
  // The guide is open while the account has no fields yet, that is while the move is still ahead, until it is folded or
  // opened by hand.
  const { data: fields } = useQuery(fieldsQuery);
  const [guideOpen, setGuideOpen] = useState<boolean | null>(null);
  const showGuide = guideOpen ?? fields?.length === 0;
  const unknown =
    id !== undefined && !devices.some((device) => device.id === id);

  return (
    <Page
      title={t("devices.title")}
      description={t("devices.intro")}
      action={
        <Button
          component={Link}
          to="/devices/new"
          leftSection={<IconPlus size={18} aria-hidden />}
        >
          {t("devices.add")}
        </Button>
      }
    >
      <Stack gap="lg">
        <Grid gap="lg">
          <Grid.Col span={{ base: 12, md: 7 }}>
            <Stack gap="sm">
              {unknown && <Text role="alert">{t("devices.notFound")}</Text>}
              {devices.length === 0 ? (
                <Card withBorder padding="md">
                  <Text>{t("devices.empty")}</Text>
                </Card>
              ) : (
                <Panel>
                  <ul className={classes.list} aria-label={t("devices.title")}>
                    {devices.map((device) => (
                      <DeviceRow
                        key={device.id}
                        device={device}
                        open={device.id === id}
                        locked={keyShown}
                        onToggle={() =>
                          // Opening and closing does not fill the browser's history.
                          void navigate(
                            device.id === id
                              ? "/devices"
                              : `/devices/${device.id}`,
                            { replace: true },
                          )
                        }
                        onKeyShown={setKeyShown}
                      />
                    ))}
                  </ul>
                </Panel>
              )}
            </Stack>
          </Grid.Col>
          <Grid.Col span={{ base: 12, md: 5 }}>
            <Card withBorder padding="md">
              <Stack gap="xs">
                <Title order={2}>{t("devices.connect.title")}</Title>
                <Text size="sm" c="dimmed">
                  {t("devices.connect.text")}
                </Text>
                <ServerAddress />
              </Stack>
            </Card>
          </Grid.Col>
        </Grid>
        <AgShareFold
          open={showGuide}
          onToggle={() => setGuideOpen(!showGuide)}
        />
      </Stack>
    </Page>
  );
}
