import {
  Alert,
  Anchor,
  Button,
  Center,
  Group,
  Paper,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { IconMailCheck, IconPlant2 } from "@tabler/icons-react";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useRequestPasswordReset } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";

/**
 * A forgotten password (ACC-05): a reset link by email. The answer never tells whether an account with the address
 * exists.
 */
export function ForgotPasswordPage() {
  const { t, i18n } = useTranslation();
  const request = useRequestPasswordReset();
  const [email, setEmail] = useState("");
  const title = t("forgot.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    request.mutate({ email, language: i18n.language });
  }

  return (
    <Center mih="100vh" p="md" component="main" bg="var(--app-ground)">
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
      </Paper>
    </Center>
  );
}
