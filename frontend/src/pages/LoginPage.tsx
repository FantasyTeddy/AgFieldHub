import {
  Button,
  Center,
  Group,
  Paper,
  PasswordInput,
  Stack,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { IconPlant2 } from "@tabler/icons-react";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useLogin } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";

/** Login with email address and password (ACC-04). Shown at any address while nobody is logged in. */
export function LoginPage() {
  const { t } = useTranslation();
  const login = useLogin();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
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
    <Center mih="100vh" p="md" component="main">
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
            <Title order={1} size="h2">
              {title}
            </Title>
            <ErrorAlert error={login.error} />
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
          </Stack>
        </form>
      </Paper>
    </Center>
  );
}
