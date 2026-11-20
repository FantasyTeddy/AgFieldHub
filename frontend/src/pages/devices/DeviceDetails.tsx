import { Button, Group, Stack, Text, TextInput, Title } from "@mantine/core";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useRenameDevice,
  useReplaceKey,
  useRevokeDevice,
  type DeviceInfo,
} from "../../api/devices.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { useFormat } from "../../i18n/format.ts";
import { ConnectInstructions, FirstContact } from "./NewDevicePage.tsx";

function RenameForm({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const rename = useRenameDevice(device.id);
  const [name, setName] = useState(device.name);

  function submit(event: FormEvent) {
    event.preventDefault();
    rename.mutate(name);
  }

  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="xs" maw={480}>
        <ErrorAlert error={rename.error} />
        <Group align="end" gap="xs" wrap="nowrap">
          <TextInput
            label={t("devices.detail.name")}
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

/**
 * What can be done with a device, shown in its opened row: rename, replace the key, revoke (DEV-01, DEV-05).
 *
 * After the key was replaced, the new key is shown on its own with the steps in AgOpenGPS, until the user is done: it is
 * never next to other actions such as revoking. The list is told, so that it keeps the row open meanwhile.
 */
export function DeviceDetails({
  device,
  onKeyShown,
}: {
  device: DeviceInfo;
  onKeyShown: (shown: boolean) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const replaceKey = useReplaceKey(device.id);
  const revoke = useRevokeDevice(device.id);

  const keyShown = replaceKey.data !== undefined;
  useEffect(() => {
    onKeyShown(keyShown);
    return () => onKeyShown(false);
  }, [keyShown, onKeyShown]);

  if (replaceKey.data) {
    return (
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
    );
  }

  return (
    <Stack gap="md">
      <Text size="sm" c="dimmed">
        {t("devices.detail.created", {
          time: format.dateTime(device.createdAt),
        })}
      </Text>
      <RenameForm device={device} />
      <Stack gap="xs">
        <Title order={3}>{t("devices.detail.keyTitle")}</Title>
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
              color="red.9"
            />
          )}
        </Group>
      </Stack>
    </Stack>
  );
}
