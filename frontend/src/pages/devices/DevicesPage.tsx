import { Button, Stack, Text, Title } from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import { useSuspenseQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Outlet, useMatch } from "react-router";
import { devicesQuery, type DeviceInfo } from "../../api/devices.ts";
import { AgShareGuide } from "../../components/AgShareGuide.tsx";
import { DeviceDot } from "../../components/DeviceDot.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { useFormat, useMinuteTick } from "../../i18n/format.ts";
import { Sheet } from "../../layout/Stage.tsx";
import { DevicesMap } from "./DevicesMap.tsx";
import type { DevicesContext } from "./devicesContext.ts";
import { ServerAddress } from "./NewDevicePage.tsx";
import classes from "./DevicesPage.module.css";
import { useFarmId, useFarmPath, useIsOwner } from "../../api/farms.ts";

/** A device in the list: its name and when it was last seen (DEV-03). It leads to its details. */
function DeviceRow({
  device,
  locked,
}: {
  device: DeviceInfo;
  locked: boolean;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const inFarm = useFarmPath();
  const path = inFarm(`/devices/${device.id}`);
  const open = useMatch(path) !== null;
  return (
    <li>
      <Link
        to={path}
        className={classes.device}
        aria-current={open ? "page" : undefined}
        aria-disabled={locked || undefined}
        onClick={(event) => {
          if (locked) {
            event.preventDefault();
          }
        }}
      >
        <DeviceDot
          connected={Boolean(device.lastSeenAt) && !device.revokedAt}
        />
        <span className={list.name}>{device.name}</span>{" "}
        <span className={classes.state}>
          {device.revokedAt
            ? t("devices.revoked")
            : device.lastSeenAt
              ? format.relativeTime(device.lastSeenAt)
              : t("devices.neverSeen")}
        </span>
      </Link>
    </li>
  );
}

/**
 * The user's devices (DEV-01, DEV-03) as a list in the panel. Beside it, on a light page: the device that is opened, or the
 * one that is added. On phones, that page takes the place of the list.
 */
export function DevicesPage() {
  const { t } = useTranslation();
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  // From here on, the map has room beside the light page.
  const wide = useMediaQuery("(min-width: 100em)", undefined, {
    getInitialValueInEffect: false,
  });
  const farmId = useFarmId();
  const inFarm = useFarmPath();
  const isOwner = useIsOwner();
  const opened = useMatch("/farms/:farmId/devices/:id")?.params.id;
  const onlyList = useMatch("/farms/:farmId/devices") !== null;
  const alone = phone && !onlyList;
  // Refreshed regularly, so that "last seen" stays current (ADR-0017).
  const { data: devices } = useSuspenseQuery({
    ...devicesQuery(farmId),
    refetchInterval: 30_000,
  });
  // A poll with unchanged data does not re-render; this keeps "2 minutes ago" true.
  useMinuteTick();
  const [keyShown, setKeyShown] = useState(false);

  return (
    <>
      {!alone && (
        <Page
          title={t("devices.title")}
          tabTitle={onlyList ? t("devices.title") : null}
        >
          {devices.length === 0 ? (
            <Text>{t(isOwner ? "devices.empty" : "devices.none")}</Text>
          ) : (
            <ul className={list.list} aria-label={t("devices.title")}>
              {devices.map((device) => (
                <DeviceRow key={device.id} device={device} locked={keyShown} />
              ))}
            </ul>
          )}
          {isOwner && (
            <div>
              {keyShown ? (
                // Like the rows: leaving would lose the key.
                <Button disabled>{t("devices.add")}</Button>
              ) : (
                <Button component={Link} to={inFarm("/devices/new")}>
                  {t("devices.add")}
                </Button>
              )}
            </div>
          )}
        </Page>
      )}
      {wide && (
        <DevicesMap
          device={devices.find((device) => device.id === opened)}
          locked={keyShown}
        />
      )}
      <Outlet
        context={
          { devices, alone, onKeyShown: setKeyShown } satisfies DevicesContext
        }
      />
    </>
  );
}

/**
 * Beside the list while no device is opened: the address for AgOpenGPS, and how to move from AgShare (UI-08). Both need the
 * key of a device, so members learn that the owners manage them (FRM-02).
 */
export function ConnectingPage() {
  const { t } = useTranslation();
  const isOwner = useIsOwner();
  if (!isOwner) {
    return (
      <Sheet label={t("devices.member.title")}>
        <Stack gap="xs" maw={640}>
          <Title order={2} fz="1.5rem">
            {t("devices.member.title")}
          </Title>
          <Text>{t("devices.member.text")}</Text>
        </Stack>
      </Sheet>
    );
  }
  return (
    <Sheet label={t("devices.connect.title")}>
      <Stack gap="xl" maw={640}>
        <Stack gap="xs">
          <Title order={2} fz="1.5rem">
            {t("devices.connect.title")}
          </Title>
          <Text>{t("devices.connect.text")}</Text>
          <ServerAddress />
        </Stack>
        <div className={classes.section}>
          <AgShareGuide />
        </div>
      </Stack>
    </Sheet>
  );
}
