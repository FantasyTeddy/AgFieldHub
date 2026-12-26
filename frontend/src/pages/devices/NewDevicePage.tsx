import {
  Alert,
  Button,
  Card,
  Group,
  List,
  Loader,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { IconCircleCheck, IconInfoCircle } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  deviceQuery,
  useCreateDevice,
  type DeviceInfo,
} from "../../api/devices.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Page } from "../../components/Page.tsx";
import { UnencryptedNote } from "../../components/UnencryptedNote.tsx";
import { isThisComputer } from "../../components/connection.ts";
import { CopyableValue, KeyDisplay } from "./KeyDisplay.tsx";

/** The address to enter in AgOpenGPS: the one this page was opened with. It is the same for every device. */
export function ServerAddress() {
  const { t } = useTranslation();
  const address = window.location.origin;
  const local = isThisComputer(window.location.hostname);
  return (
    <>
      <CopyableValue label={t("devices.new.serverAddress")} value={address} />
      {local && (
        <Alert color="yellow" icon={<IconInfoCircle aria-hidden />}>
          {t("devices.new.localhost")}
        </Alert>
      )}
      <UnencryptedNote place="address" />
    </>
  );
}

/** How AgOpenGPS is connected, with the server address and the key to enter (DEV-02, UI-08). */
export function ConnectInstructions({ apiKey }: { apiKey: string }) {
  const { t } = useTranslation();
  return (
    <Stack>
      <List type="ordered" spacing="xs">
        <List.Item>{t("devices.new.step1")}</List.Item>
        <List.Item>{t("devices.new.step2")}</List.Item>
        <List.Item>{t("devices.new.step3")}</List.Item>
        <List.Item>{t("devices.new.step4")}</List.Item>
      </List>
      <ServerAddress />
      <KeyDisplay apiKey={apiKey} />
    </Stack>
  );
}

/**
 * Waits for the device's next request with its key and confirms it without reloading the page (DEV-02). The device is
 * the one returned with the key: any later contact must have used that key, because a replaced key stops working.
 */
export function FirstContact({
  device: withKey,
  done,
}: {
  device: DeviceInfo;
  done?: ReactNode;
}) {
  const { t } = useTranslation();
  const contacted = (device: DeviceInfo | undefined) =>
    !!device?.lastSeenAt && device.lastSeenAt !== withKey.lastSeenAt;
  const { data: device } = useQuery({
    ...deviceQuery(withKey.id),
    initialData: withKey,
    refetchInterval: (query) => (contacted(query.state.data) ? false : 3000),
  });

  // An output element announces the change to screen readers.
  return (
    <output style={{ display: "block" }}>
      {contacted(device) ? (
        <Alert
          color="green"
          icon={<IconCircleCheck aria-hidden />}
          title={t("devices.new.connected", { name: device.name })}
        >
          {done}
        </Alert>
      ) : (
        <Group gap="sm">
          <Loader size="sm" aria-hidden />
          <Text>{t("devices.new.waiting")}</Text>
        </Group>
      )}
    </output>
  );
}

/** The set-up wizard: name, connection instructions with the key, live confirmation (DEV-02, DEV-04, DEV-05). */
export function NewDevicePage() {
  const { t } = useTranslation();
  const create = useCreateDevice();
  const [name, setName] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();
    create.mutate(name);
  }

  const created = create.data;
  return (
    <Page
      title={t("devices.new.title")}
      back={{ to: "/devices", label: t("devices.back") }}
    >
      <Alert icon={<IconInfoCircle aria-hidden />} maw={640}>
        {t("devices.new.recommendation")}
      </Alert>
      {created === undefined ? (
        <Card withBorder padding="md" maw={640}>
          <form onSubmit={submit} noValidate>
            <Stack>
              <ErrorAlert error={create.error} />
              <TextInput
                label={t("devices.new.name")}
                description={t("devices.new.nameHint")}
                required
                maxLength={100}
                value={name}
                onChange={(event) => setName(event.currentTarget.value)}
              />
              <div>
                <Button type="submit" loading={create.isPending}>
                  {t("devices.new.create")}
                </Button>
              </div>
            </Stack>
          </form>
        </Card>
      ) : (
        <Stack maw={640}>
          <Title order={2}>{t("devices.new.connectTitle")}</Title>
          <ConnectInstructions apiKey={created.apiKey} />
          <FirstContact
            device={created.device}
            done={
              <Button component={Link} to="/devices" mt="xs">
                {t("devices.new.done")}
              </Button>
            }
          />
        </Stack>
      )}
    </Page>
  );
}
