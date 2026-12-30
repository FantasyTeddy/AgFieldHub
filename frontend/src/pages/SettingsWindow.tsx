import {
  Button,
  Input,
  PasswordInput,
  SegmentedControl,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useId, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { ColorScheme, UnitSystem } from "../api/client.ts";
import {
  useChangeEmail,
  useChangePassword,
  useDeleteAccount,
  useRequiredAccount,
  useSetName,
  useSetPreferences,
} from "../api/session.ts";
import { ErrorAlert, LoadError } from "../components/ErrorText.tsx";
import { NameInput } from "../components/NameInput.tsx";
import {
  emailProblems,
  nameProblems,
  newPasswordProblems,
  useFormErrors,
} from "../components/useFormErrors.ts";
import { useFormat } from "../i18n/format.ts";
import { languages } from "../i18n/i18n.ts";
import { AppWindow, WindowBody, WindowSection } from "../layout/AppWindow.tsx";
import { useTabTitle } from "../layout/windows.ts";

/** The name of the person (FRM-07). */
function NameForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const change = useSetName();
  const errors = useFormErrors(change.error, { name: nameProblems });
  const [name, setName] = useState(account.name ?? "");
  function submit(event: FormEvent) {
    event.preventDefault();
    change.mutate(name, { onSuccess: (saved) => setName(saved.name ?? "") });
  }
  return (
    <WindowSection title={t("settings.name.title")} help={t("name.help")}>
      <form onSubmit={submit} noValidate>
        <Stack gap="sm">
          <ErrorAlert error={errors.form} />
          <NameInput
            value={name}
            onChange={(value) => {
              setName(value);
              // The message about the last change goes away once the user enters something new.
              if (change.isSuccess) {
                change.reset();
              }
            }}
            problem={errors.at("name")}
            help={false}
          />
          <div>
            <Button type="submit" variant="default" loading={change.isPending}>
              {t("settings.name.save")}
            </Button>
          </div>
          <Text size="sm" c="dimmed" aria-live="polite">
            {change.isSuccess ? t("settings.name.saved") : ""}
          </Text>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** The email address, which is also the login, confirmed with the current password (UI-09). */
function EmailForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const change = useChangeEmail();
  const errors = useFormErrors(change.error, {
    email: emailProblems,
    current: ["WrongPassword"],
  });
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
    <WindowSection
      title={t("settings.email.title")}
      help={t("settings.email.current", { email: account.email })}
    >
      <form onSubmit={submit}>
        <Stack gap="sm">
          <ErrorAlert error={errors.form} />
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
            {...errors.at("email")}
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
            {...errors.at("current")}
            autoComplete="current-password"
            required
            value={password}
            onChange={(event) => {
              setPassword(event.currentTarget.value);
              clearSaved();
            }}
          />
          <div>
            <Button type="submit" variant="default" loading={change.isPending}>
              {t("settings.email.save")}
            </Button>
          </div>
          <Text size="sm" c="dimmed" aria-live="polite">
            {!change.isSuccess
              ? ""
              : change.data.confirmationSent
                ? t("settings.email.sent", { email: change.variables.email })
                : t("settings.email.saved")}
          </Text>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** The password; changing it logs out all other sessions (UI-09, ADR-0018). */
function PasswordForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const change = useChangePassword();
  const errors = useFormErrors(change.error, {
    next: newPasswordProblems,
    current: ["WrongPassword"],
  });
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
    <WindowSection
      title={t("settings.password.title")}
      help={t("settings.password.help")}
    >
      <form onSubmit={submit}>
        <Stack gap="sm">
          <ErrorAlert error={errors.form} />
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
            {...errors.at("current")}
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
            {...errors.at("next")}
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
            <Button type="submit" variant="default" loading={change.isPending}>
              {t("settings.password.save")}
            </Button>
          </div>
          <Text size="sm" c="dimmed" aria-live="polite">
            {change.isSuccess ? t("settings.password.saved") : ""}
          </Text>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** Deleting the own account (ACC-09), confirmed with the password. */
function DeleteAccountForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const remove = useDeleteAccount();
  const errors = useFormErrors(remove.error, { current: ["WrongPassword"] });
  const format = useFormat();
  const [password, setPassword] = useState("");
  function submit(event: FormEvent) {
    event.preventDefault();
    remove.mutate(password, {
      // The login page follows; the date stays in view there until the user closes it.
      onSuccess: (deletion) =>
        notifications.show({
          message: t("settings.delete.done", {
            date: format.date(deletion.dueAt),
          }),
          autoClose: false,
        }),
    });
  }
  return (
    <WindowSection
      title={t("settings.delete.title")}
      help={t("settings.delete.help")}
    >
      <form onSubmit={submit}>
        <Stack gap="sm">
          <ErrorAlert error={errors.form} />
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
            {...errors.at("current")}
            autoComplete="current-password"
            required
            value={password}
            onChange={(event) => setPassword(event.currentTarget.value)}
          />
          <div>
            <Button
              type="submit"
              variant="outline"
              color="red"
              loading={remove.isPending}
            >
              {t("settings.delete.submit")}
            </Button>
          </div>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** A choice between a few values, all of them in view. */
function Choice<T extends string>({
  label,
  help,
  value,
  options,
  disabled,
  onChange,
}: {
  label: string;
  help?: string;
  value: T;
  options: { value: T; label: string }[];
  disabled: boolean;
  onChange: (value: T) => void;
}) {
  const id = useId();
  return (
    <Input.Wrapper
      label={label}
      labelElement="div"
      labelProps={{ id }}
      description={help}
      descriptionProps={{ mt: 6 }}
      inputWrapperOrder={["label", "input", "description"]}
    >
      <div>
        <SegmentedControl
          aria-labelledby={id}
          value={value}
          data={options}
          disabled={disabled}
          onChange={onChange}
        />
      </div>
    </Input.Wrapper>
  );
}

/** Account settings (UI-09), as a window. */
export function SettingsWindow({ onClose }: { onClose: () => void }) {
  // Until the user chooses a language, the shown one is the browser's (LANG-01).
  const { t, i18n } = useTranslation();
  const account = useRequiredAccount();
  const preferences = useSetPreferences();
  useTabTitle(t("settings.title"));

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
    <AppWindow title={t("settings.title")} size="46rem" onClose={onClose}>
      <WindowBody>
        <NameForm />
        <WindowSection title={t("settings.display")}>
          <Stack gap="md">
            {/* Without the server, the note of the window says it. */}
            <LoadError error={preferences.error} />
            <Choice
              label={t("settings.language")}
              value={i18n.language}
              options={languages.map((language) => ({
                value: language,
                label: t(`languages.${language}`),
              }))}
              disabled={preferences.isPending}
              onChange={(language) => save({ language })}
            />
            <Choice
              label={t("settings.unitSystem")}
              help={
                account.unitSystem === "Imperial"
                  ? t("settings.imperialHelp")
                  : t("settings.metricHelp")
              }
              value={account.unitSystem}
              options={[
                { value: "Metric", label: t("settings.metric") },
                { value: "Imperial", label: t("settings.imperial") },
              ]}
              disabled={preferences.isPending}
              onChange={(unitSystem) => save({ unitSystem })}
            />
            <Choice
              label={t("settings.colorScheme")}
              help={
                account.colorScheme === "Auto"
                  ? t("settings.colorAutoHelp")
                  : undefined
              }
              value={account.colorScheme}
              options={[
                { value: "Auto", label: t("settings.colorAuto") },
                { value: "Light", label: t("settings.colorLight") },
                { value: "Dark", label: t("settings.colorDark") },
              ]}
              disabled={preferences.isPending}
              onChange={(colorScheme) => save({ colorScheme })}
            />
            <Text size="sm" c="dimmed" aria-live="polite">
              {preferences.isSuccess ? t("settings.saved") : ""}
            </Text>
          </Stack>
        </WindowSection>
        <EmailForm />
        <PasswordForm />
        <DeleteAccountForm />
      </WindowBody>
    </AppWindow>
  );
}
