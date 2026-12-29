import { Anchor, Button, PasswordInput, Stack, Text } from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useNavigate } from "react-router";
import { useResetPassword } from "../api/admin.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import {
  newPasswordProblems,
  useFormErrors,
} from "../components/useFormErrors.ts";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicPage } from "../layout/PublicPage.tsx";

/**
 * Sets a new password with a reset link (ACC-05), and logs in. The link holds the account and a one-time token after "#",
 * which the browser never sends to a server; the page sends them in its request.
 */
export function ResetPasswordPage() {
  const { t } = useTranslation();
  const search = new URLSearchParams(useLocation().hash.slice(1));
  const navigate = useNavigate();
  const reset = useResetPassword();
  const errors = useFormErrors(reset.error, { password: newPasswordProblems });
  const [password, setPassword] = useState("");
  const userId = search.get("user");
  const token = search.get("token");
  const title = t("reset.title");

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
    <PublicPage title={title}>
      <form onSubmit={submit} noValidate>
        <Stack>
          {!userId || !token ? (
            <>
              <Text role="alert">{t("reset.missing")}</Text>
              <Anchor component={Link} to="/">
                {t("invitation.toLogin")}
              </Anchor>
            </>
          ) : (
            <>
              <ErrorAlert error={errors.form} />
              <PasswordInput
                label={t("reset.password")}
                {...errors.at("password")}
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
    </PublicPage>
  );
}
