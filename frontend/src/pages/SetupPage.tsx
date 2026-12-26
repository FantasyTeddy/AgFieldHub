import {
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
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useSetUp } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicFrame } from "../layout/PublicFrame.tsx";

/**
 * The first start (ACC-01): creates the admin account with the set-up code. Shown at any address until AgFieldHub is set
 * up.
 */
export function SetupPage() {
  const { t } = useTranslation();
  const setUp = useSetUp();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const title = t("setup.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    setUp.mutate({ email, password, code });
  }

  return (
    <PublicFrame>
      <Paper withBorder shadow="sm" p="lg" w="100%" maw={440}>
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
            <Text>{t("setup.intro")}</Text>
            <ErrorAlert error={setUp.error} />
            <TextInput
              label={t("setup.email")}
              type="email"
              autoComplete="username"
              required
              value={email}
              onChange={(event) => setEmail(event.currentTarget.value)}
            />
            <PasswordInput
              label={t("setup.password")}
              description={t("setup.passwordRules")}
              autoComplete="new-password"
              required
              value={password}
              onChange={(event) => setPassword(event.currentTarget.value)}
            />
            <TextInput
              label={t("setup.code")}
              description={t("setup.codeHelp")}
              autoComplete="off"
              spellCheck={false}
              required
              value={code}
              onChange={(event) => setCode(event.currentTarget.value)}
            />
            <UnencryptedNote place="password" />
            <Button type="submit" loading={setUp.isPending}>
              {t("setup.submit")}
            </Button>
          </Stack>
        </form>
      </Paper>
    </PublicFrame>
  );
}
