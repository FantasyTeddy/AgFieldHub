import {
  Alert,
  Anchor,
  Button,
  PasswordInput,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { OperatorText } from "../components/OperatorText.tsx";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { ApiProblem } from "../api/client.ts";
import { useFarmName } from "../api/farms.ts";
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
import { PublicPage } from "../layout/PublicPage.tsx";

/**
 * Login with email address and password (ACC-04). Shown at any address while nobody is logged in. The operator's welcome
 * text (ACC-10) is below the form.
 */
export function LoginPage() {
  const { t, i18n } = useTranslation();
  const login = useLogin();
  const resend = useResendConfirmation();
  const notConfirmed =
    login.error instanceof ApiProblem &&
    login.error.code === "EmailNotConfirmed";
  // The account is to be deleted: said only after the right password, with the way to keep it (ACC-09).
  const deletion =
    login.error instanceof ApiProblem &&
    login.error.code === "DeletionScheduled"
      ? login.error
      : null;
  const deletionDueAt = deletion?.detail ?? null;
  // They are kept with the account (FRM-05).
  const farms = deletion?.farms ?? [];
  const nameOf = useFarmName();
  const format = useFormat();
  const registrationOpen = useRegistrationOpen();
  const passwordResetByEmail = usePasswordResetByEmail();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const welcome = textFor(useSiteTexts()?.welcome, i18n.language);
  const title = t("login.title");

  function submit(event: FormEvent) {
    event.preventDefault();
    login.mutate({ email, password });
  }

  return (
    <PublicPage
      title={title}
      end={
        // After the form, also for screen readers. The form neither waits for the text nor depends on it.
        welcome && (
          <OperatorText text={welcome.text} language={welcome.language} />
        )
      }
    >
      <form onSubmit={submit} noValidate>
        <Stack>
          {deletionDueAt ? (
            <Alert variant="light" color="yellow" role="alert">
              <Stack gap="sm">
                <Text size="sm">
                  {farms.length === 0
                    ? t("login.deletionScheduled", {
                        date: format.date(deletionDueAt),
                      })
                    : t("login.deletionScheduledWith", {
                        date: format.date(deletionDueAt),
                        count: farms.length,
                        farms: farms.map(nameOf).join(", "),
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
            <Anchor component={Link} to="/forgot-password" size="sm">
              {t("login.forgot")}
            </Anchor>
          )}
          {registrationOpen && (
            <Anchor component={Link} to="/sign-up" size="sm">
              {t("login.signUp")}
            </Anchor>
          )}
        </Stack>
      </form>
    </PublicPage>
  );
}
