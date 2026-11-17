import {
  Alert,
  Button,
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
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  deviceQuery,
  useCreateDevice,
  type NewDeviceInfo,
} from "../../api/devices.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Page } from "../../components/Page.tsx";
import { CopyableValue, KeyDisplay } from "./KeyDisplay.tsx";

/** How AgOpenGPS is connected, with the server address and the key to enter (DEV-02, UI-08). */
export function ConnectInstructions({ apiKey }: { apiKey: string }) {
  const { t } = useTranslation();
  const address = window.location.origin;
  const local = ["localhost", "127.0.0.1", "[::1]"].includes(
    window.location.hostname,
  );
  return (
    <Stack>
      <List type="ordered" spacing="xs">
        <List.Item>{t("devices.new.step1")}</List.Item>
        <List.Item>{t("devices.new.step2")}</List.Item>
        <List.Item>{t("devices.new.step3")}</List.Item>
        <List.Item>{t("devices.new.step4")}</List.Item>
      </List>
      <CopyableValue label={t("devices.new.serverAddress")} value={address} />
      {local && (
        <Alert color="yellow" icon={<IconInfoCircle aria-hidden />}>
          {t("devices.new.localhost")}
        </Alert>
      )}
      <KeyDisplay apiKey={apiKey} />
    </Stack>
  );
}

/** Waits for the device's first contact and confirms it without reloading the page (DEV-02). */
function FirstContact({ created }: { created: NewDeviceInfo }) {
  const { t } = useTranslation();
  const { data: device } = useQuery({
    ...deviceQuery(created.device.id),
    initialData: created.device,
    refetchInterval: (query) => (query.state.data?.lastSeenAt ? false : 3000),
  });

  // An output element announces the change to screen readers.
  return (
    <output style={{ display: "block" }}>
      {device.lastSeenAt ? (
        <Alert
          color="green"
          icon={<IconCircleCheck aria-hidden />}
          title={t("devices.new.connected", { name: device.name })}
        >
          <Button component={Link} to="/devices" mt="xs">
            {t("devices.new.done")}
          </Button>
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
    <Page title={t("devices.new.title")}>
      <Alert icon={<IconInfoCircle aria-hidden />} maw={640}>
        {t("devices.new.recommendation")}
      </Alert>
      {created === undefined ? (
        <form onSubmit={submit} noValidate>
          <Stack maw={480}>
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
      ) : (
        <Stack maw={640}>
          <Title order={2} size="h3">
            {t("devices.new.connectTitle")}
          </Title>
          <ConnectInstructions apiKey={created.apiKey} />
          <FirstContact created={created} />
        </Stack>
      )}
    </Page>
  );
}
