import { Button, Group, Stack, Text, TextInput } from "@mantine/core";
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
import { fieldsQuery, type FieldListItem } from "../../api/fields.ts";
import { trashQuery, type TrashItem } from "../../api/trash.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import list from "../../components/PanelList.module.css";
import { useFormErrors } from "../../components/useFormErrors.ts";
import { useFormat } from "../../i18n/format.ts";
import { markerOf } from "../fields/marker.ts";
import { useDevicesContext, useKeyShown } from "./devicesContext.ts";
import { DeviceSheet, SheetHeading } from "./DeviceSheet.tsx";
import { ConnectInstructions, FirstContact } from "./NewDevicePage.tsx";
import classes from "./DevicesPage.module.css";
import { useFarmId, useFarmPath, useIsOwner } from "../../api/farms.ts";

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

/** What the device did to a field, for example "Uploaded, version 3". Other kinds are actions in the web interface. */
function useChangeText(): (activity: Activity) => string {
  const { t } = useTranslation();
  return ({ kind, versionNumber }) => {
    const number = versionNumber ?? "";
    switch (kind) {
      case "Upload":
        return t("devices.changes.uploaded", { number });
      case "Conflict":
        return t("devices.changes.conflict", { number });
      case "Deletion":
        return t("devices.changes.deleted");
      case "Restoration":
        return t("devices.changes.restored", { number });
      default:
        return "";
    }
  };
}

/** The shape of a field as the lists show it: with its marker, or dashed if it is in the trash. */
function ChangedShape({
  fieldId,
  fields,
  trash,
}: {
  fieldId: string;
  fields: FieldListItem[] | undefined;
  trash: TrashItem[] | undefined;
}) {
  const field = fields?.find((each) => each.id === fieldId);
  if (field) {
    return <FieldShape boundary={field.boundary} marker={markerOf(field)} />;
  }
  const trashed = trash?.find((each) => each.id === fieldId);
  return <FieldShape boundary={trashed?.boundary} trashed />;
}

/** The fields the device changed last, each with the last thing the device did to it (DEV-06). */
function LastChanges({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const format = useFormat();
  const text = useChangeText();
  const farmId = useFarmId();
  const inFarm = useFarmPath();
  // Refreshed as often as "last seen" (ADR-0017).
  const refetchInterval = 30_000;
  const query = useQuery({
    ...deviceActivityQuery(farmId, device.id),
    refetchInterval,
  });
  // Only for the shapes: the list needs no message if they are missing, but waits for them, so that none appears late.
  const fields = useQuery({ ...fieldsQuery(farmId), refetchInterval });
  const trash = useQuery({ ...trashQuery(farmId), refetchInterval });
  const ready = !fields.isPending && !trash.isPending;
  return (
    <section className={classes.section} aria-labelledby="changes-title">
      <SheetHeading id="changes-title" fz="lg" mb="xs">
        {t("devices.changes.title")}
      </SheetHeading>
      <LoadError error={query.error} />
      {query.data?.length === 0 && (
        <Text c="dimmed">{t("devices.changes.none")}</Text>
      )}
      {ready && query.data && query.data.length > 0 && (
        <ul className={classes.changes}>
          {query.data.map((entry) => (
            <li key={entry.fieldId}>
              <ChangedShape
                fieldId={entry.fieldId}
                fields={fields.data}
                trash={trash.data}
              />
              <Link
                to={inFarm(`/fields/${entry.fieldId}`)}
                className={`${list.link} ${list.name}`}
              >
                {entry.fieldName}
              </Link>
              <time dateTime={entry.time}>{format.moment(entry.time)}</time>
              <span className={classes.change}>{text(entry)}</span>
            </li>
          ))}
        </ul>
      )}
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
      <SheetHeading id="key-title" fz="lg">
        {t("devices.detail.keyTitle")}
      </SheetHeading>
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
  const inFarm = useFarmPath();
  return (
    <Stack
      gap="xs"
      component="section"
      className={classes.section}
      aria-labelledby="delete-title"
    >
      <SheetHeading id="delete-title" fz="lg">
        {t("devices.delete.title")}
      </SheetHeading>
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
              await navigate(inFarm("/devices"), { replace: true });
            }}
            color="red"
          />
        </div>
      )}
    </Stack>
  );
}

/**
 * A device beside the list: its name, what it did last, its key and deleting it (DEV-01, DEV-05, DEV-06). Members see only
 * what it did (FRM-02).
 *
 * After the key was replaced, the new key is shown on its own with the steps in AgOpenGPS, until the user is done: it is
 * never next to other actions such as revoking. The list is told, so that it opens no other device meanwhile.
 */
function DeviceDetails({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const format = useFormat();
  const replaceKey = useReplaceKey(device.id);
  const isOwner = useIsOwner();
  useKeyShown(replaceKey.data !== undefined);

  if (replaceKey.data) {
    return (
      <DeviceSheet title={device.name}>
        <Stack maw={640}>
          <SheetHeading>{t("devices.detail.replacedTitle")}</SheetHeading>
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
      {isOwner && (
        <div className={classes.section}>
          <RenameForm device={device} />
        </div>
      )}
      <LastChanges device={device} />
      {isOwner && (
        <>
          <KeySection device={device} replaceKey={replaceKey} />
          <DeleteSection device={device} />
        </>
      )}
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
