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
import { lazy, Suspense, useEffect, useState, type FormEvent } from "react";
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
import { useFormat } from "../i18n/format.ts";
import { PublicFrame } from "../layout/PublicFrame.tsx";

const Markdown = lazy(() => import("../components/Markdown.tsx"));

/** Login with email address and password (ACC-04). Shown at any address while nobody is logged in. */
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
      <Paper withBorder shadow="sm" p="lg" w="100%" maw={400}>
        <form onSubmit={submit} noValidate>
          <Stack>
            <Group gap="xs">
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
            {welcome && (
              // The form does not wait for the text.
              <Suspense>
                <Markdown text={welcome.text} language={welcome.language} />
              </Suspense>
            )}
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
      </Paper>
    </PublicFrame>
  );
}
