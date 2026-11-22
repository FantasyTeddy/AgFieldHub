import {
  Anchor,
  Center,
  Group,
  Loader,
  Paper,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { IconPlant2 } from "@tabler/icons-react";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useNavigate } from "react-router";
import { useConfirmAccount } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";

/**
 * The link of the confirmation mail (ACC-02): confirms the address of a new account and logs in. The account and the token
 * follow "#", which the browser never sends to a server.
 */
export function ConfirmEmailPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const search = new URLSearchParams(useLocation().hash.slice(1));
  const userId = search.get("user");
  const token = search.get("token");
  const confirm = useConfirmAccount();
  const started = useRef(false);
  const title = t("confirm.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  // The link is opened once; the confirmation starts by itself.
  useEffect(() => {
    if (!started.current && userId && token) {
      started.current = true;
      confirm.mutate(
        { userId, token },
        { onSuccess: () => void navigate("/", { replace: true }) },
      );
    }
  }, [confirm, navigate, token, userId]);

  return (
    <Center mih="100vh" p="md" component="main" bg="var(--app-ground)">
      <Paper withBorder shadow="sm" p="lg" w="100%" maw={400}>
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
          ) : confirm.isError ? (
            <ErrorAlert error={confirm.error} />
          ) : (
            <Group gap="xs">
              <Loader size="sm" />
              <Text>{t("confirm.working")}</Text>
            </Group>
          )}
          <Anchor component={Link} to="/" size="sm">
            {t("confirm.toLogin")}
          </Anchor>
        </Stack>
      </Paper>
    </Center>
  );
}
