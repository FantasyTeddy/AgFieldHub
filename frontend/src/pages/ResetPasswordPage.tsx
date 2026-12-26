import {
  Button,
  Group,
  Paper,
  PasswordInput,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { IconPlant2 } from "@tabler/icons-react";
import { useEffect, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate } from "react-router";
import { useResetPassword } from "../api/admin.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicFrame } from "../layout/PublicFrame.tsx";

/**
 * Sets a new password with a reset link (ACC-05), and logs in. The link holds the account and a one-time token after "#",
 * which the browser never sends to a server; the page sends them in its request.
 */
export function ResetPasswordPage() {
  const { t } = useTranslation();
  const search = new URLSearchParams(useLocation().hash.slice(1));
  const navigate = useNavigate();
  const reset = useResetPassword();
  const [password, setPassword] = useState("");
  const userId = search.get("user");
  const token = search.get("token");
  const title = t("reset.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (userId && token) {
      reset.mutate(
        { userId, token, password },
        { onSuccess: () => void navigate("/", { replace: true }) },
      );
    }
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
            {!userId || !token ? (
              <Text role="alert">{t("reset.missing")}</Text>
            ) : (
              <>
                <ErrorAlert error={reset.error} />
                <PasswordInput
                  label={t("reset.password")}
                  description={t("reset.rules")}
                  autoComplete="new-password"
                  required
                  value={password}
                  onChange={(event) => setPassword(event.currentTarget.value)}
                />
                <UnencryptedNote place="password" />
                <Button type="submit" loading={reset.isPending}>
                  {t("reset.submit")}
                </Button>
              </>
            )}
          </Stack>
        </form>
      </Paper>
    </PublicFrame>
  );
}
