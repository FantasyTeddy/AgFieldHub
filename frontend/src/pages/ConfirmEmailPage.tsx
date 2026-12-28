import { Anchor, Button, PasswordInput, Stack, Text } from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useNavigate } from "react-router";
import { ApiProblem } from "../api/client.ts";
import { useConfirmAccount } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { inputError } from "../components/useFormErrors.ts";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicPage } from "../layout/PublicPage.tsx";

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
  const wrongPassword =
    confirm.error instanceof ApiProblem &&
    confirm.error.code === "WrongPassword";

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
    <PublicPage title={title}>
      <form onSubmit={submit} noValidate>
        <Stack>
          {!userId || !token ? (
            <Text role="alert">{t("errors.InvalidLink")}</Text>
          ) : (
            <>
              <Text>{t("confirm.intro")}</Text>
              <ErrorAlert error={wrongPassword ? null : confirm.error} />
              <PasswordInput
                label={t("confirm.password")}
                {...(wrongPassword && inputError(t("confirm.wrongPassword")))}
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
    </PublicPage>
  );
}
