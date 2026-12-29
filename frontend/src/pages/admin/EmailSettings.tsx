import {
  Alert,
  Button,
  Group,
  NumberInput,
  PasswordInput,
  Select,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { IconCheck } from "@tabler/icons-react";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { flushSync } from "react-dom";
import classes from "./Admin.module.css";
import { useTranslation } from "react-i18next";
import {
  useClearEmail,
  useSaveEmail,
  useTestEmail,
  type EmailSettings,
} from "../../api/admin.ts";
import { useRequiredAccount } from "../../api/session.ts";
import type { components } from "../../api/schema.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { WindowSection } from "../../layout/AppWindow.tsx";

type Current = components["schemas"]["EmailSettingsInfo"];
type Security = components["schemas"]["SmtpSecurity"];

const securities: Security[] = ["StartTls", "Tls", "None"];

/** The form for the SMTP server. The saved password is never shown; leaving the field empty keeps it. */
function EmailForm({
  current,
  onDone,
}: {
  current: Current | null;
  onDone: () => void;
}) {
  const { t } = useTranslation();
  const save = useSaveEmail();
  const [form, setForm] = useState<EmailSettings>({
    host: current?.host ?? "",
    port: current?.port ?? 587,
    security: current?.security ?? "StartTls",
    user: current?.user ?? "",
    password: null,
    senderAddress: current?.senderAddress ?? "",
    senderName: current?.senderName ?? "",
  });
  // The focus follows the work (NFR-09): the button that opened the form is gone.
  const firstField = useRef<HTMLInputElement>(null);
  useEffect(() => firstField.current?.focus(), []);
  const set = (change: Partial<EmailSettings>) =>
    setForm((before) => ({ ...before, ...change }));

  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(form, { onSuccess: onDone });
  }

  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="sm">
        <ErrorAlert error={save.error} />
        {/* Server and port belong together: one help line for both, before the inputs as everywhere, so that the two
            inputs line up. Screen readers read it with either input, from a hidden copy in each; the visible line is
            hidden from them, so that it is not read twice. */}
        <Stack gap={4}>
          <Text size="xs" c="dimmed" aria-hidden>
            {t("admin.email.hostHelp")}
          </Text>
          <Group align="flex-start" gap="sm" grow preventGrowOverflow={false}>
            <TextInput
              ref={firstField}
              label={t("admin.email.host")}
              description={t("admin.email.hostHelp")}
              descriptionProps={{ className: classes.visuallyHidden }}
              required
              value={form.host ?? ""}
              onChange={(event) => set({ host: event.currentTarget.value })}
              style={{ flex: "3 1 220px" }}
            />
            <NumberInput
              label={t("admin.email.port")}
              description={t("admin.email.hostHelp")}
              descriptionProps={{ className: classes.visuallyHidden }}
              required
              min={1}
              max={65535}
              allowDecimal={false}
              value={form.port}
              onChange={(value) =>
                set({ port: typeof value === "number" ? value : 0 })
              }
              style={{ flex: "1 1 100px" }}
            />
          </Group>
        </Stack>
        <Select
          label={t("admin.email.security")}
          data={securities.map((security) => ({
            value: security,
            label: t(`admin.email.${security}`),
          }))}
          value={form.security}
          onChange={(value) => {
            const security = securities.find((item) => item === value);
            if (security) {
              set({
                security,
                port:
                  security === "Tls"
                    ? 465
                    : security === "StartTls"
                      ? 587
                      : form.port,
              });
            }
          }}
          allowDeselect={false}
        />
        <TextInput
          label={t("admin.email.user")}
          description={t("admin.email.userHelp")}
          autoComplete="off"
          value={form.user ?? ""}
          onChange={(event) => set({ user: event.currentTarget.value })}
        />
        <PasswordInput
          label={t("admin.email.password")}
          description={
            current?.passwordSet ? t("admin.email.passwordKept") : undefined
          }
          autoComplete="new-password"
          value={form.password ?? ""}
          onChange={(event) =>
            // An untouched field keeps the saved password.
            set({
              password:
                event.currentTarget.value === ""
                  ? null
                  : event.currentTarget.value,
            })
          }
        />
        <TextInput
          label={t("admin.email.senderAddress")}
          description={t("admin.email.senderAddressHelp")}
          type="email"
          required
          value={form.senderAddress ?? ""}
          onChange={(event) =>
            set({ senderAddress: event.currentTarget.value })
          }
        />
        <TextInput
          label={t("admin.email.senderName")}
          description={t("admin.email.senderNameHelp")}
          value={form.senderName ?? ""}
          onChange={(event) => set({ senderName: event.currentTarget.value })}
        />
        <Group gap="xs">
          <Button type="submit" loading={save.isPending}>
            {t("admin.email.save")}
          </Button>
          <Button variant="default" onClick={onDone}>
            {t("admin.email.cancel")}
          </Button>
        </Group>
      </Stack>
    </form>
  );
}

/** Email in the Server tab (ACC-05): not set up, or a summary with a test mail. */
export function EmailSettingsSection({ current }: { current: Current | null }) {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const [editing, setEditing] = useState(false);
  const editButton = useRef<HTMLButtonElement>(null);
  function close() {
    flushSync(() => setEditing(false));
    editButton.current?.focus();
  }
  const test = useTestEmail();
  const clear = useClearEmail();

  return (
    <WindowSection title={t("admin.email.title")}>
      <Stack gap="sm">
        {editing ? (
          <EmailForm current={current} onDone={close} />
        ) : current === null ? (
          <>
            <Text size="sm" c="dimmed">
              {t("admin.email.notSet")}
            </Text>
            <Group>
              <Button
                ref={editButton}
                variant="default"
                onClick={() => setEditing(true)}
              >
                {t("admin.email.setUp")}
              </Button>
            </Group>
          </>
        ) : (
          <>
            <Text size="sm">
              {t("admin.email.summary", {
                sender: current.senderAddress,
                host: current.host,
              })}
            </Text>
            <ErrorAlert error={test.error ?? clear.error} />
            {test.isSuccess && (
              <Alert
                variant="light"
                color="green"
                icon={<IconCheck aria-hidden />}
              >
                {t("admin.email.testSent", { email: account.email })}
              </Alert>
            )}
            <Group gap="xs">
              <Button
                variant="default"
                loading={test.isPending}
                onClick={() => test.mutate()}
              >
                {t("admin.email.test")}
              </Button>
              <Button
                ref={editButton}
                variant="default"
                onClick={() => setEditing(true)}
              >
                {t("admin.email.change")}
              </Button>
              <ConfirmButton
                label={t("admin.email.switchOff")}
                title={t("admin.email.switchOffTitle")}
                summary={t("admin.email.switchOffSummary")}
                onConfirm={() => clear.mutateAsync()}
              />
            </Group>
          </>
        )}
      </Stack>
    </WindowSection>
  );
}
