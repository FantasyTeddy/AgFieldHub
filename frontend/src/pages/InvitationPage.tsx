import {
  Anchor,
  Button,
  Group,
  Loader,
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
import { useAcceptInvitation, useInvitationLookup } from "../api/admin.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicFrame } from "../layout/PublicFrame.tsx";

/**
 * Creates the account of an invitation (ACC-02, ACC-05): the address is given, the invited person chooses a password. The
 * token follows "#" in the link, which the browser never sends to a server.
 */
export function InvitationPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const token = new URLSearchParams(useLocation().hash.slice(1)).get("token");
  const lookup = useInvitationLookup(token);
  const accept = useAcceptInvitation();
  const [password, setPassword] = useState("");
  const title = t("invitation.title");
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  function submit(event: FormEvent) {
    event.preventDefault();
    if (token) {
      accept.mutate(
        { token, password },
        { onSuccess: () => void navigate("/", { replace: true }) },
      );
    }
  }

  return (
    <PublicFrame>
      <Paper withBorder shadow="sm" p="lg" w="100%" maw={420}>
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
            {token === null || lookup.isError ? (
              <>
                <Text role="alert">{t("errors.InvalidLink")}</Text>
                <Anchor component={Link} to="/">
                  {t("invitation.toLogin")}
                </Anchor>
              </>
            ) : lookup.data === undefined ? (
              <Loader size="sm" aria-label={t("invitation.title")} />
            ) : (
              <>
                <Text>{t("invitation.intro")}</Text>
                <ErrorAlert error={accept.error} />
                {/* As text, so that a long address wraps instead of being cut off on a phone. */}
                <Text
                  fw={650}
                  aria-label={t("invitation.email")}
                  style={{ overflowWrap: "anywhere" }}
                >
                  {lookup.data.email}
                </Text>
                <PasswordInput
                  label={t("invitation.password")}
                  description={t("invitation.rules")}
                  autoComplete="new-password"
                  required
                  value={password}
                  onChange={(event) => setPassword(event.currentTarget.value)}
                />
                <UnencryptedNote place="password" />
                <Button type="submit" loading={accept.isPending}>
                  {t("invitation.submit")}
                </Button>
              </>
            )}
          </Stack>
        </form>
      </Paper>
    </PublicFrame>
  );
}
