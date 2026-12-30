import {
  Alert,
  Button,
  Group,
  List,
  Loader,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { IconCircleCheck, IconInfoCircle } from "@tabler/icons-react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  deviceQuery,
  devicesQuery,
  useCreateDevice,
  type DeviceInfo,
} from "../../api/devices.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { useFormErrors } from "../../components/useFormErrors.ts";
import { DeviceSheet, SheetHeading } from "./DeviceSheet.tsx";
import { useKeyShown } from "./devicesContext.ts";
import { UnencryptedNote } from "../../components/UnencryptedNote.tsx";
import { isThisComputer } from "../../components/connection.ts";
import { CopyableValue, KeyDisplay } from "./KeyDisplay.tsx";
import { useFarmId, useFarmPath, useIsOwner } from "../../api/farms.ts";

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
export function FirstContact({ device: withKey }: { device: DeviceInfo }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const farmId = useFarmId();
  const contacted = (device: DeviceInfo | undefined) =>
    !!device?.lastSeenAt && device.lastSeenAt !== withKey.lastSeenAt;
  const { data: device } = useQuery({
    ...deviceQuery(farmId, withKey.id),
    initialData: withKey,
    refetchInterval: (query) => (contacted(query.state.data) ? false : 3000),
  });
  const isContacted = contacted(device);
  // The list beside it says when each device was last seen.
  useEffect(() => {
    if (isContacted) {
      void queryClient.invalidateQueries({
        queryKey: devicesQuery(farmId).queryKey,
        exact: true,
      });
    }
  }, [isContacted, queryClient, farmId]);

  // An output element announces the change to screen readers.
  return (
    <output style={{ display: "block" }}>
      {isContacted ? (
        <Alert
          color="green"
          icon={<IconCircleCheck aria-hidden />}
          title={t("devices.new.connected", { name: device.name })}
        />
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
  const inFarm = useFarmPath();
  const errors = useFormErrors(create.error, { name: ["InvalidDeviceName"] });
  const [name, setName] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();
    create.mutate(name);
  }

  const created = create.data;
  const isOwner = useIsOwner();
  useKeyShown(created !== undefined);
  // A key that is shown stays, also if the user has just lost the role: it is shown only once.
  if (!isOwner && created === undefined) {
    return (
      <DeviceSheet title={t("devices.member.title")}>
        <Text>{t("devices.member.text")}</Text>
      </DeviceSheet>
    );
  }
  return (
    <DeviceSheet
      // A page of its own after the form: its title is new and gets the focus.
      key={created?.device.id}
      title={
        created === undefined
          ? t("devices.new.title")
          : t("devices.new.createdTitle", { name: created.device.name })
      }
      focus={created !== undefined}
    >
      {created === undefined && (
        <Alert icon={<IconInfoCircle aria-hidden />} maw={640}>
          {t("devices.new.recommendation")}
        </Alert>
      )}
      {created === undefined ? (
        <form onSubmit={submit} noValidate>
          <Stack maw={640}>
            <ErrorAlert error={errors.form} />
            <TextInput
              label={t("devices.new.name")}
              {...errors.at("name")}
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
          <SheetHeading>{t("devices.new.connectTitle")}</SheetHeading>
          <ConnectInstructions apiKey={created.apiKey} />
          <FirstContact device={created.device} />
          <div>
            <Button component={Link} to={inFarm("/devices")}>
              {t("devices.new.done")}
            </Button>
          </div>
        </Stack>
      )}
    </DeviceSheet>
  );
}
