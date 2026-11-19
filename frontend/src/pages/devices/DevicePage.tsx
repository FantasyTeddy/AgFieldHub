import {
  Badge,
  Button,
  Card,
  Group,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useParams } from "react-router";
import {
  deviceQuery,
  useRenameDevice,
  useReplaceKey,
  useRevokeDevice,
  type DeviceInfo,
  type NewDeviceInfo,
} from "../../api/devices.ts";
import { ApiProblem } from "../../api/client.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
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
          <Button type="submit" loading={rename.isPending}>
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

/** After the key was replaced: the new key with the steps in AgOpenGPS, until the user is done (DEV-05). */
function ReplacedKey({
  replaced,
  onDone,
}: {
  replaced: NewDeviceInfo;
  onDone: () => void;
}) {
  const { t } = useTranslation();
  return (
    <Page
      title={replaced.device.name}
      back={{ to: "/devices", label: t("devices.back") }}
    >
      <Stack maw={640}>
        <Title order={2}>{t("devices.detail.replacedTitle")}</Title>
        <ConnectInstructions apiKey={replaced.apiKey} />
        <FirstContact device={replaced.device} />
        <div>
          <Button onClick={onDone}>{t("devices.new.done")}</Button>
        </div>
      </Stack>
    </Page>
  );
}

function DeviceDetails({ device }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const format = useFormat();
  const replaceKey = useReplaceKey(device.id);
  const revoke = useRevokeDevice(device.id);

  // The new key is shown on its own, so that it is never next to other actions such as revoking.
  if (replaceKey.data) {
    return (
      <ReplacedKey
        replaced={replaceKey.data}
        onDone={() => replaceKey.reset()}
      />
    );
  }

  return (
    <Page
      title={device.name}
      back={{ to: "/devices", label: t("devices.back") }}
      badges={
        device.revokedAt && (
          <Badge color="gray" variant="light">
            {t("devices.revoked")}
          </Badge>
        )
      }
      description={[
        ...(device.revokedAt
          ? []
          : [
              device.lastSeenAt
                ? t("devices.lastSeen", {
                    time: format.relativeTime(device.lastSeenAt),
                  })
                : t("devices.neverSeen"),
            ]),
        t("devices.detail.created", {
          time: format.dateTime(device.createdAt),
        }),
      ].join(" · ")}
    >
      <Card withBorder padding="md" maw={640}>
        <RenameForm device={device} />
      </Card>

      <Card withBorder padding="md" maw={640}>
        <Stack gap="xs">
          <Title order={2}>{t("devices.detail.keyTitle")}</Title>
          <Text>{t("devices.detail.keyHelp")}</Text>
          <ErrorAlert error={replaceKey.error} />
          <div>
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
          </div>
        </Stack>
      </Card>

      {!device.revokedAt && (
        <Card withBorder padding="md" maw={640}>
          <Stack gap="xs">
            <Title order={2}>{t("devices.detail.revokeTitle")}</Title>
            <Text>{t("devices.detail.revokeHelp")}</Text>
            <ErrorAlert error={revoke.error} />
            <div>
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
            </div>
          </Stack>
        </Card>
      )}
    </Page>
  );
}

/** A device: rename, replace the key, revoke (DEV-01, DEV-05). */
export function DevicePage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const query = useQuery(deviceQuery(id));

  if (query.isPending) {
    return <Loading />;
  }
  if (query.error instanceof ApiProblem && query.error.status === 404) {
    return <Page title={t("devices.notFound")} />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  return <DeviceDetails key={query.data.id} device={query.data} />;
}
