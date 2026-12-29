import {
  Anchor,
  Button,
  Group,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useParams } from "react-router";
import type { Activity } from "../../api/dashboard.ts";
import {
  deviceActivityQuery,
  useDeleteDevice,
  useRenameDevice,
  useReplaceKey,
  useRevokeDevice,
  type DeviceInfo,
} from "../../api/devices.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { useFormErrors } from "../../components/useFormErrors.ts";
import { useFormat } from "../../i18n/format.ts";
import { useDevicesContext, useKeyShown } from "./devicesContext.ts";
import { DeviceSheet } from "./DeviceSheet.tsx";
import { ConnectInstructions, FirstContact } from "./NewDevicePage.tsx";
import classes from "./DevicesPage.module.css";

function RenameForm({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const rename = useRenameDevice(device.id);
  const errors = useFormErrors(rename.error, { name: ["InvalidDeviceName"] });
  const [name, setName] = useState(device.name);

  function submit(event: FormEvent) {
    event.preventDefault();
    rename.mutate(name);
  }

  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="xs" maw={480}>
        <ErrorAlert error={errors.form} />
        <Group align="end" gap="xs" wrap="nowrap">
          <TextInput
            label={t("devices.detail.name")}
            {...errors.at("name")}
            required
            maxLength={100}
            value={name}
            onChange={(event) => setName(event.currentTarget.value)}
            style={{ flex: 1, minWidth: 0 }}
          />
          <Button type="submit" variant="default" loading={rename.isPending}>
            {t("devices.detail.save")}
          </Button>
        </Group>
        <Text size="sm" c="dimmed" aria-live="polite">
          {rename.isSuccess ? t("devices.detail.saved") : ""}
        </Text>
      </Stack>
    </form>
  );
}

/** What the device did, for example "Uploaded Mill Field, version 3". Other kinds are actions in the web interface. */
function useChangeText(): (activity: Activity) => string {
  const { t } = useTranslation();
  return ({ kind, fieldName: field, versionNumber }) => {
    const number = versionNumber ?? "";
    switch (kind) {
      case "Upload":
        return t("devices.changes.uploaded", { field, number });
      case "Conflict":
        return t("devices.changes.conflict", { field });
      case "Deletion":
        return t("devices.changes.deleted", { field });
      case "Restoration":
        return t("devices.changes.restored", { field, number });
      default:
        return field;
    }
  };
}

/** What the device did last (DEV-06), each entry leading to its field. */
function LastChanges({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const format = useFormat();
  const text = useChangeText();
  // Refreshed as often as "last seen" (ADR-0017).
  const query = useQuery({
    ...deviceActivityQuery(device.id),
    refetchInterval: 30_000,
  });
  return (
    <section className={classes.section} aria-labelledby="changes-title">
      <Title order={3} id="changes-title" fz="lg" mb="xs">
        {t("devices.changes.title")}
      </Title>
      <LoadError error={query.error} />
      {query.data?.length === 0 && (
        <Text c="dimmed">{t("devices.changes.none")}</Text>
      )}
      <ul className={classes.changes}>
        {query.data?.map((entry, index) => (
          <li key={`${entry.time}:${index}`}>
            <Anchor component={Link} to={`/fields/${entry.fieldId}`} fw={700}>
              {text(entry)}
            </Anchor>
            <time dateTime={entry.time}>{format.moment(entry.time)}</time>
          </li>
        ))}
      </ul>
    </section>
  );
}

/** The key of the device: replacing and revoking it (DEV-01, DEV-05). */
function KeySection({
  device,
  replaceKey,
}: {
  device: DeviceInfo;
  replaceKey: ReturnType<typeof useReplaceKey>;
}) {
  const { t } = useTranslation();
  const revoke = useRevokeDevice(device.id);
  return (
    <Stack
      gap="xs"
      component="section"
      className={classes.section}
      aria-labelledby="key-title"
    >
      <Title order={3} id="key-title" fz="lg">
        {t("devices.detail.keyTitle")}
      </Title>
      <Text size="sm">{t("devices.detail.keyHelp")}</Text>
      {!device.revokedAt && (
        <Text size="sm">{t("devices.detail.revokeHelp")}</Text>
      )}
      <ErrorAlert error={replaceKey.error ?? revoke.error} />
      <Group gap="xs">
        <ConfirmButton
          label={t("devices.detail.replaceKey")}
          title={t("devices.detail.replaceTitle", { name: device.name })}
          summary={t("devices.detail.replaceSummary", {
            name: device.name,
          })}
          highlight={{
            title: t("devices.detail.replaceWarning"),
            text: t("devices.detail.replaceWarningText"),
            warning: true,
          }}
          onConfirm={() => replaceKey.mutateAsync()}
        />
        {!device.revokedAt && (
          <ConfirmButton
            label={t("devices.detail.revoke")}
            title={t("devices.detail.revokeQuestion", {
              name: device.name,
            })}
            summary={t("devices.detail.revokeSummary")}
            highlight={{
              title: t("devices.detail.revokeWarning"),
              warning: true,
            }}
            details={t("devices.detail.revokeDetails")}
            onConfirm={() => revoke.mutateAsync()}
            // The darker red keeps white text readable (NFR-09).
            color="red"
          />
        )}
      </Group>
    </Stack>
  );
}

/** Deletes a device that never sent anything, or says why the device stays (DEV-01). */
function DeleteSection({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const remove = useDeleteDevice(device.id);
  return (
    <Stack
      gap="xs"
      component="section"
      className={classes.section}
      aria-labelledby="delete-title"
    >
      <Title order={3} id="delete-title" fz="lg">
        {t("devices.delete.title")}
      </Title>
      <Text size="sm">
        {t(
          device.canDelete ? "devices.delete.help" : "devices.delete.inHistory",
        )}
      </Text>
      <ErrorAlert error={remove.error} />
      {device.canDelete && (
        <div>
          <ConfirmButton
            label={t("devices.delete.action")}
            title={t("devices.delete.question", { name: device.name })}
            summary={t("devices.delete.summary")}
            highlight={{ title: t("devices.delete.warning"), warning: true }}
            onConfirm={async () => {
              await remove.mutateAsync();
              await navigate("/devices", { replace: true });
            }}
            color="red"
          />
        </div>
      )}
    </Stack>
  );
}

/**
 * A device beside the list: its name, what it did last, its key and deleting it (DEV-01, DEV-05, DEV-06).
 *
 * After the key was replaced, the new key is shown on its own with the steps in AgOpenGPS, until the user is done: it is
 * never next to other actions such as revoking. The list is told, so that it opens no other device meanwhile.
 */
function DeviceDetails({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const format = useFormat();
  const replaceKey = useReplaceKey(device.id);
  useKeyShown(replaceKey.data !== undefined);

  if (replaceKey.data) {
    return (
      <DeviceSheet title={device.name}>
        <Stack maw={640}>
          <Title order={3}>{t("devices.detail.replacedTitle")}</Title>
          <ConnectInstructions apiKey={replaceKey.data.apiKey} />
          <FirstContact device={replaceKey.data.device} />
          <div>
            <Button onClick={() => replaceKey.reset()}>
              {t("devices.new.done")}
            </Button>
          </div>
        </Stack>
      </DeviceSheet>
    );
  }
  return (
    <DeviceSheet
      title={device.name}
      description={[
        device.revokedAt
          ? t("devices.revoked")
          : device.lastSeenAt
            ? t("devices.lastSeen", {
                time: format.relativeTime(device.lastSeenAt),
              })
            : t("devices.neverSeen"),
        t("devices.detail.created", { time: format.date(device.createdAt) }),
      ].join(", ")}
    >
      <div className={classes.section}>
        <RenameForm device={device} />
      </div>
      <LastChanges device={device} />
      <KeySection device={device} replaceKey={replaceKey} />
      <DeleteSection device={device} />
    </DeviceSheet>
  );
}

/** The device of the address, or that it does not exist. */
export function DevicePage() {
  const { t } = useTranslation();
  const { id } = useParams();
  const { devices } = useDevicesContext();
  const device = devices.find((candidate) => candidate.id === id);
  return device ? (
    <DeviceDetails key={device.id} device={device} />
  ) : (
    <DeviceSheet title={t("devices.notFound")} />
  );
}
