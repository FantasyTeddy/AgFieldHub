import {
  Alert,
  Anchor,
  Button,
  Group,
  Paper,
  PasswordInput,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { IconPlant2 } from "@tabler/icons-react";
import { OperatorText } from "../components/OperatorText.tsx";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { ApiProblem } from "../api/client.ts";
import {
  useLogin,
  usePasswordResetByEmail,
  useRegistrationOpen,
  useResendConfirmation,
} from "../api/session.ts";
import { textFor, useSiteTexts } from "../api/siteTexts.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { useFormat } from "../i18n/format.ts";
import { PublicFrame } from "../layout/PublicFrame.tsx";
import classes from "./LoginPage.module.css";

/**
 * Login with email address and password (ACC-04). Shown at any address while nobody is logged in. The operator's welcome
 * text (ACC-10) is in a green panel beside the form, or below it on narrow screens.
 */
export function LoginPage() {
  const { t, i18n } = useTranslation();
  const login = useLogin();
  const resend = useResendConfirmation();
  const notConfirmed =
    login.error instanceof ApiProblem &&
    login.error.code === "EmailNotConfirmed";
  // The account is to be deleted: said only after the right password, with the way to keep it (ACC-09).
  const deletionDueAt =
    login.error instanceof ApiProblem &&
    login.error.code === "DeletionScheduled"
      ? (login.error.detail ?? null)
      : null;
  const format = useFormat();
  const registrationOpen = useRegistrationOpen();
  const passwordResetByEmail = usePasswordResetByEmail();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const welcome = textFor(useSiteTexts()?.welcome, i18n.language);
  const title = t("login.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    login.mutate({ email, password });
  }

  return (
    <PublicFrame>
      <Paper
        withBorder
        shadow="sm"
        className={classes.panel}
        data-welcome={welcome ? true : undefined}
      >
        <form onSubmit={submit} noValidate className={classes.form}>
          <Stack>
            <Group gap="xs" className={classes.name}>
              <IconPlant2
                size={28}
                aria-hidden
                color="var(--mantine-primary-color-filled)"
              />
              <Text component="span" fw={700} size="lg">
                {name}
              </Text>
            </Group>
            <Title order={1}>{title}</Title>
            {deletionDueAt ? (
              <Alert variant="light" color="orange" role="alert">
                <Stack gap="sm">
                  <Text size="sm">
                    {t("login.deletionScheduled", {
                      date: format.date(deletionDueAt),
                    })}
                  </Text>
                  <div>
                    <Button
                      variant="default"
                      loading={login.isPending}
                      onClick={() =>
                        login.mutate({ email, password, cancelDeletion: true })
                      }
                    >
                      {t("login.cancelDeletion")}
                    </Button>
                  </div>
                </Stack>
              </Alert>
            ) : (
              <ErrorAlert error={login.error} />
            )}
            {notConfirmed &&
              (resend.isSuccess ? (
                <Text size="sm">{t("login.resent")}</Text>
              ) : (
                <Button
                  variant="default"
                  loading={resend.isPending}
                  onClick={() =>
                    resend.mutate({ email, language: i18n.language })
                  }
                >
                  {t("login.resend")}
                </Button>
              ))}
            <TextInput
              label={t("login.email")}
              type="email"
              autoComplete="username"
              required
              value={email}
              onChange={(event) => setEmail(event.currentTarget.value)}
            />
            <PasswordInput
              label={t("login.password")}
              autoComplete="current-password"
              required
              value={password}
              onChange={(event) => setPassword(event.currentTarget.value)}
            />
            <UnencryptedNote place="password" />
            <Button type="submit" loading={login.isPending}>
              {t("login.submit")}
            </Button>
            {passwordResetByEmail && (
              <Anchor
                component={Link}
                to="/forgot-password"
                size="sm"
                ta="center"
              >
                {t("login.forgot")}
              </Anchor>
            )}
            {registrationOpen && (
              <Anchor component={Link} to="/sign-up" size="sm" ta="center">
                {t("login.signUp")}
              </Anchor>
            )}
          </Stack>
        </form>
        {welcome && (
          // After the form, also for screen readers. The form neither waits for the text nor depends on it.
          <div className={classes.welcome}>
            <Group gap="xs" className={classes.welcomeName}>
              <IconPlant2 size={28} aria-hidden />
              <Text component="span" fw={700} size="lg">
                {name}
              </Text>
            </Group>
            <OperatorText text={welcome.text} language={welcome.language} />
          </div>
        )}
      </Paper>
    </PublicFrame>
  );
}
