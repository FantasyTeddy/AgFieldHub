import { Alert, Anchor, Button, Stack, Text, TextInput } from "@mantine/core";
import { IconMailCheck } from "@tabler/icons-react";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useRequestPasswordReset } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { PublicPage } from "../layout/PublicPage.tsx";

/**
 * A forgotten password (ACC-05): a reset link by email. The answer never tells whether an account with the address
 * exists.
 */
export function ForgotPasswordPage() {
  const { t, i18n } = useTranslation();
  const request = useRequestPasswordReset();
  const [email, setEmail] = useState("");
  const title = t("forgot.title");

  function submit(event: FormEvent) {
    event.preventDefault();
    request.mutate({ email, language: i18n.language });
  }

  return (
    <PublicPage title={title}>
      <form onSubmit={submit} noValidate>
        <Stack>
          {request.isSuccess ? (
            <Alert
              variant="light"
              color="green"
              icon={<IconMailCheck aria-hidden />}
            >
              {t("forgot.sent")}
            </Alert>
          ) : (
            <>
              <Text>{t("forgot.intro")}</Text>
              <ErrorAlert error={request.error} />
              <TextInput
                label={t("forgot.email")}
                type="email"
                autoComplete="username"
                required
                value={email}
                onChange={(event) => setEmail(event.currentTarget.value)}
              />
              <Button type="submit" loading={request.isPending}>
                {t("forgot.submit")}
              </Button>
            </>
          )}
          <Anchor component={Link} to="/" size="sm">
            {t("forgot.back")}
          </Anchor>
        </Stack>
      </form>
    </PublicPage>
  );
}
