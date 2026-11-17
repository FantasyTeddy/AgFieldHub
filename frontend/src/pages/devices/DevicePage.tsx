import {
  Anchor,
  Button,
  Group,
  Modal,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { IconArrowLeft } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useParams } from "react-router";
import {
  deviceQuery,
  useRenameDevice,
  useReplaceKey,
  useRevokeDevice,
  type DeviceInfo,
  type NewDeviceInfo,
} from "../../api/devices.ts";
import { ApiProblem } from "../../api/client.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";
import { DeviceStatus } from "./DevicesPage.tsx";
import { ConnectInstructions, FirstContact } from "./NewDevicePage.tsx";

/** A button that asks before it acts. */
function ConfirmButton({
  label,
  question,
  onConfirm,
  loading,
  color,
}: {
  label: string;
  question: string;
  onConfirm: () => void;
  loading: boolean;
  color?: string;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button variant="default" color={color} onClick={() => setOpen(true)}>
        {label}
      </Button>
      <Modal
        opened={open}
        onClose={() => setOpen(false)}
        title={label}
        centered
      >
        <Stack>
          <Text>{question}</Text>
          <Group justify="flex-end">
            <Button variant="default" onClick={() => setOpen(false)}>
              {t("devices.detail.cancel")}
            </Button>
            <Button
              color={color}
              loading={loading}
              onClick={() => {
                onConfirm();
                setOpen(false);
              }}
            >
              {label}
            </Button>
          </Group>
        </Stack>
      </Modal>
    </>
  );
}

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
    <Page title={replaced.device.name}>
      <Stack maw={640}>
        <Title order={2} size="h3">
          {t("devices.detail.replacedTitle")}
        </Title>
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
    <Page title={device.name}>
      <Anchor component={Link} to="/devices">
        <Group gap={4} component="span">
          <IconArrowLeft size={16} aria-hidden />
          {t("devices.back")}
        </Group>
      </Anchor>
      <Stack gap={2}>
        <DeviceStatus device={device} />
        <Text size="sm" c="dimmed">
          {t("devices.detail.created", {
            time: format.dateTime(device.createdAt),
          })}
        </Text>
      </Stack>

      <RenameForm device={device} />

      <Stack gap="xs" maw={640}>
        <Title order={2} size="h4">
          {t("devices.detail.keyTitle")}
        </Title>
        <Text>{t("devices.detail.keyHelp")}</Text>
        <ErrorAlert error={replaceKey.error} />
        <div>
          <ConfirmButton
            label={t("devices.detail.replaceKey")}
            question={t("devices.detail.replaceConfirm", { name: device.name })}
            onConfirm={() => replaceKey.mutate()}
            loading={replaceKey.isPending}
          />
        </div>
      </Stack>

      {!device.revokedAt && (
        <Stack gap="xs" maw={640}>
          <Title order={2} size="h4">
            {t("devices.detail.revokeTitle")}
          </Title>
          <Text>{t("devices.detail.revokeHelp")}</Text>
          <ErrorAlert error={revoke.error} />
          <div>
            <ConfirmButton
              label={t("devices.detail.revoke")}
              question={t("devices.detail.revokeConfirm", {
                name: device.name,
              })}
              onConfirm={() => revoke.mutate()}
              loading={revoke.isPending}
              color="red"
            />
          </div>
        </Stack>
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
