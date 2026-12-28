import {
  Anchor,
  Button,
  Loader,
  PasswordInput,
  Stack,
  Text,
} from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useNavigate } from "react-router";
import { useAcceptInvitation, useInvitationLookup } from "../api/admin.ts";
import { isUnreachable } from "../api/reachability.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import {
  newPasswordProblems,
  useFormErrors,
} from "../components/useFormErrors.ts";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicPage } from "../layout/PublicPage.tsx";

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
  const errors = useFormErrors(accept.error, { password: newPasswordProblems });
  const [password, setPassword] = useState("");
  const title = t("invitation.title");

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
    <PublicPage title={title}>
      <form onSubmit={submit} noValidate>
        <Stack>
          {isUnreachable(lookup.error) ? (
            <ErrorAlert error={lookup.error} />
          ) : token === null || lookup.isError ? (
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
              <ErrorAlert error={errors.form} />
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
                {...errors.at("password")}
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
    </PublicPage>
  );
}
