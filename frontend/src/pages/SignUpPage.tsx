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
import { IconMailCheck, IconPlant2 } from "@tabler/icons-react";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { useRegistrationOpen, useSignUp } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicFrame } from "../layout/PublicFrame.tsx";

/** Signing up without an invitation, while the admin allows it (ACC-02). */
export function SignUpPage() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const open = useRegistrationOpen();
  const signUp = useSignUp();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const title = t("signUp.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    signUp.mutate(
      { email, password, language: i18n.language },
      {
        onSuccess: (result) => {
          if (result.session) {
            void navigate("/", { replace: true });
          }
        },
      },
    );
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
            {signUp.data?.confirmationSent ? (
              <Alert
                variant="light"
                color="green"
                icon={<IconMailCheck aria-hidden />}
              >
                {t("signUp.checkMail", { email })}
              </Alert>
            ) : open ? (
              <>
                <ErrorAlert error={signUp.error} />
                <TextInput
                  label={t("signUp.email")}
                  type="email"
                  autoComplete="username"
                  required
                  value={email}
                  onChange={(event) => setEmail(event.currentTarget.value)}
                />
                <PasswordInput
                  label={t("signUp.password")}
                  description={t("signUp.rules")}
                  autoComplete="new-password"
                  required
                  value={password}
                  onChange={(event) => setPassword(event.currentTarget.value)}
                />
                <UnencryptedNote place="password" />
                <Button type="submit" loading={signUp.isPending}>
                  {t("signUp.submit")}
                </Button>
              </>
            ) : (
              <Text role="alert">{t("signUp.closed")}</Text>
            )}
            <Anchor component={Link} to="/" size="sm">
              {t("signUp.haveAccount")}
            </Anchor>
          </Stack>
        </form>
      </Paper>
    </PublicFrame>
  );
}
