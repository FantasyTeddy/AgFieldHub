import {
  Button,
  Fieldset,
  Grid,
  PasswordInput,
  Radio,
  Select,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { ColorScheme, UnitSystem } from "../api/client.ts";
import {
  useChangeEmail,
  useChangePassword,
  useRequiredAccount,
  useSetPreferences,
} from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { Page } from "../components/Page.tsx";
import { languages } from "../i18n/i18n.ts";

/** The email address, which is also the login, confirmed with the current password (UI-09). */
function EmailForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const change = useChangeEmail();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  /** The message about the last change goes away once the user enters something new. */
  function clearSaved() {
    if (change.isSuccess) {
      change.reset();
    }
  }
  function submit(event: FormEvent) {
    event.preventDefault();
    change.mutate(
      { email, currentPassword: password },
      {
        onSuccess: () => {
          setEmail("");
          setPassword("");
        },
      },
    );
  }
  return (
    <Fieldset legend={t("settings.email.title")}>
      <form onSubmit={submit}>
        <Stack>
          <Text size="sm">
            {t("settings.email.current", { email: account.email })}
          </Text>
          <ErrorAlert error={change.error} />
          {/* Tells password managers which saved login this form belongs to. */}
          <input
            type="text"
            name="username"
            autoComplete="username"
            value={account.email}
            readOnly
            hidden
          />
          <TextInput
            label={t("settings.email.new")}
            type="email"
            autoComplete="email"
            required
            value={email}
            onChange={(event) => {
              setEmail(event.currentTarget.value);
              clearSaved();
            }}
          />
          <PasswordInput
            label={t("settings.currentPassword")}
            autoComplete="current-password"
            required
            value={password}
            onChange={(event) => {
              setPassword(event.currentTarget.value);
              clearSaved();
            }}
          />
          <div>
            <Button type="submit" loading={change.isPending}>
              {t("settings.email.save")}
            </Button>
          </div>
          <Text size="sm" c="dimmed" aria-live="polite">
            {change.isSuccess ? t("settings.email.saved") : ""}
          </Text>
        </Stack>
      </form>
    </Fieldset>
  );
}

/** The password; changing it logs out all other sessions (UI-09, ADR-0018). */
function PasswordForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const change = useChangePassword();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  /** The message about the last change goes away once the user enters something new. */
  function clearSaved() {
    if (change.isSuccess) {
      change.reset();
    }
  }
  function submit(event: FormEvent) {
    event.preventDefault();
    change.mutate(
      { currentPassword: current, newPassword: next },
      {
        onSuccess: () => {
          setCurrent("");
          setNext("");
        },
      },
    );
  }
  return (
    <Fieldset legend={t("settings.password.title")}>
      <form onSubmit={submit}>
        <Stack>
          <Text size="sm">{t("settings.password.help")}</Text>
          <ErrorAlert error={change.error} />
          {/* Tells password managers which saved login this form belongs to. */}
          <input
            type="text"
            name="username"
            autoComplete="username"
            value={account.email}
            readOnly
            hidden
          />
          <PasswordInput
            label={t("settings.currentPassword")}
            autoComplete="current-password"
            required
            value={current}
            onChange={(event) => {
              setCurrent(event.currentTarget.value);
              clearSaved();
            }}
          />
          <PasswordInput
            label={t("settings.password.new")}
            description={t("settings.password.rules")}
            autoComplete="new-password"
            required
            value={next}
            onChange={(event) => {
              setNext(event.currentTarget.value);
              clearSaved();
            }}
          />
          <div>
            <Button type="submit" loading={change.isPending}>
              {t("settings.password.save")}
            </Button>
          </div>
          <Text size="sm" c="dimmed" aria-live="polite">
            {change.isSuccess ? t("settings.password.saved") : ""}
          </Text>
        </Stack>
      </form>
    </Fieldset>
  );
}

/** Account settings (UI-09). */
export function SettingsPage() {
  // Until the user chooses a language, the shown one is the browser's (LANG-01).
  const { t, i18n } = useTranslation();
  const account = useRequiredAccount();
  const preferences = useSetPreferences();

  function save(change: {
    language?: string;
    unitSystem?: UnitSystem;
    colorScheme?: ColorScheme;
  }) {
    preferences.mutate({
      // A language the user has not chosen stays unchosen, so that the browser's language keeps being used (LANG-01).
      language: change.language ?? account.language ?? null,
      unitSystem: change.unitSystem ?? account.unitSystem,
      colorScheme: change.colorScheme ?? account.colorScheme,
    });
  }

  return (
    <Page title={t("settings.title")}>
      {/* How the pages look on the left, how the user signs in on the right; below each other on narrow screens. */}
      <Grid gap="lg">
        <Grid.Col span={{ base: 12, md: 5 }}>
          <Fieldset legend={t("settings.display")}>
            <Stack>
              <ErrorAlert error={preferences.error} />
              <Select
                label={t("settings.language")}
                data={languages.map((language) => ({
                  value: language,
                  label: t(`languages.${language}`),
                }))}
                value={i18n.language}
                onChange={(language) => language && save({ language })}
                allowDeselect={false}
                disabled={preferences.isPending}
              />
              <Radio.Group
                label={t("settings.unitSystem")}
                disabled={preferences.isPending}
                value={account.unitSystem}
                onChange={(value) =>
                  save({
                    unitSystem: value === "Imperial" ? "Imperial" : "Metric",
                  })
                }
              >
                <Stack gap="xs" mt="xs">
                  <Radio value="Metric" label={t("settings.metric")} />
                  <Radio value="Imperial" label={t("settings.imperial")} />
                </Stack>
              </Radio.Group>
              <Radio.Group
                label={t("settings.colorScheme")}
                disabled={preferences.isPending}
                value={account.colorScheme}
                onChange={(value) =>
                  save({
                    colorScheme:
                      value === "Dark"
                        ? "Dark"
                        : value === "Light"
                          ? "Light"
                          : "Auto",
                  })
                }
              >
                <Stack gap="xs" mt="xs">
                  <Radio value="Auto" label={t("settings.colorAuto")} />
                  <Radio value="Light" label={t("settings.colorLight")} />
                  <Radio value="Dark" label={t("settings.colorDark")} />
                </Stack>
              </Radio.Group>
              <Text size="sm" c="dimmed" aria-live="polite">
                {preferences.isSuccess ? t("settings.saved") : ""}
              </Text>
            </Stack>
          </Fieldset>
        </Grid.Col>
        <Grid.Col span={{ base: 12, md: 7 }}>
          <Stack gap="lg">
            <EmailForm />
            <PasswordForm />
          </Stack>
        </Grid.Col>
      </Grid>
    </Page>
  );
}
