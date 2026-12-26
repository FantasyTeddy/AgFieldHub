import {
  Alert,
  Anchor,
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
import { Link, useLocation, useNavigate } from "react-router";
import { ApiProblem } from "../api/client.ts";
import { useConfirmAccount } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicFrame } from "../layout/PublicFrame.tsx";

/**
 * The link of the confirmation mail (ACC-02): confirms the address of a new account with the password chosen at sign-up,
 * and logs in. Only whoever signed up knows that password, so the owner of an address someone else signed up with is not
 * logged in to that account. The account and the token follow "#", which the browser never sends to a server.
 */
export function ConfirmEmailPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const search = new URLSearchParams(useLocation().hash.slice(1));
  const userId = search.get("user");
  const token = search.get("token");
  const confirm = useConfirmAccount();
  const [password, setPassword] = useState("");
  const title = t("confirm.title");
  const name = t("app.name");
  const wrongPassword =
    confirm.error instanceof ApiProblem &&
    confirm.error.code === "WrongPassword";

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (userId && token) {
      confirm.mutate(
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
              <Text role="alert">{t("errors.InvalidLink")}</Text>
            ) : (
              <>
                <Text>{t("confirm.intro")}</Text>
                {wrongPassword ? (
                  <Alert variant="light" color="red" role="alert">
                    {t("confirm.wrongPassword")}
                  </Alert>
                ) : (
                  <ErrorAlert error={confirm.error} />
                )}
                <PasswordInput
                  label={t("confirm.password")}
                  autoComplete="current-password"
                  required
                  value={password}
                  onChange={(event) => setPassword(event.currentTarget.value)}
                />
                <UnencryptedNote place="password" />
                <Button type="submit" loading={confirm.isPending}>
                  {t("confirm.submit")}
                </Button>
              </>
            )}
            <Anchor component={Link} to="/" size="sm">
              {t("confirm.toLogin")}
            </Anchor>
          </Stack>
        </form>
      </Paper>
    </PublicFrame>
  );
}
