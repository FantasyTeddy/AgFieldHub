import {
  Anchor,
  Button,
  Loader,
  PasswordInput,
  Stack,
  Text,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useNavigate } from "react-router";
import { useAcceptInvitation, useInvitationLookup } from "../api/admin.ts";
import { farmPath, useFarmName } from "../api/farms.ts";
import { isUnreachable } from "../api/reachability.ts";
import { useAccount } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { NameInput } from "../components/NameInput.tsx";
import {
  nameProblems,
  newPasswordProblems,
  useFormErrors,
} from "../components/useFormErrors.ts";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { useFocusAfterChange } from "../layout/focus.ts";
import { PublicPage } from "../layout/PublicPage.tsx";
import { JoinWithAccount, JoinWithNewAccount } from "./JoinFarm.tsx";
import { LoginPage } from "./LoginPage.tsx";
import { NamePage } from "./NamePage.tsx";

/** Creates the account of an admin's invitation: the address is given, the invited person enters a name and a password. */
function NewAccountForm({
  email,
  error,
  pending,
  onAccept,
}: {
  email: string;
  error: unknown;
  pending: boolean;
  onAccept: (account: { name: string; password: string }) => void;
}) {
  const { t } = useTranslation();
  const errors = useFormErrors(error, {
    name: nameProblems,
    password: newPasswordProblems,
  });
  const [name, setName] = useState("");
  const [password, setPassword] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();
    onAccept({ name, password });
  }

  return (
    <form onSubmit={submit} noValidate>
      <Stack>
        <Text>{t("invitation.intro")}</Text>
        <ErrorAlert error={errors.form} />
        {/* As text, so that a long address wraps instead of being cut off on a phone. */}
        <Text
          fw={650}
          aria-label={t("invitation.email")}
          style={{ overflowWrap: "anywhere" }}
        >
          {email}
        </Text>
        <NameInput
          value={name}
          onChange={setName}
          problem={errors.at("name")}
        />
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
        <Button type="submit" loading={pending}>
          {t("invitation.submit")}
        </Button>
      </Stack>
    </form>
  );
}

function isLoggingIn(state: unknown): boolean {
  return typeof state === "object" && state !== null && "logIn" in state;
}

/**
 * Accepts the invitation of an admin, which creates an account (ACC-02, ACC-05), or of an owner to a farm, which someone joins
 * with an account or a new one (FRM-03). The token follows "#" in the link, which the browser never sends to a server.
 */
export function InvitationPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const nameOf = useFarmName();
  const account = useAccount();
  const location = useLocation();
  const token = new URLSearchParams(location.hash.slice(1)).get("token");
  const accept = useAcceptInvitation();
  // Once the link is used up, the page is only there until the next one is.
  const lookup = useInvitationLookup(token, !accept.isSuccess);
  const invited = lookup.data;
  const farm = invited?.farm ?? null;
  const loggingIn = account === null && isLoggingIn(location.state);
  // Logging in and "Use another account" replace the page, and the link or button with the focus.
  useFocusAfterChange(
    `${loggingIn} ${account?.id} ${account?.name === null} ${lookup.isPending}`,
  );

  function sayJoined(name: string | null) {
    notifications.show({ message: t("join.done", { farm: nameOf(name) }) });
  }

  if (token === null || !invited || accept.isSuccess) {
    return (
      <PublicPage title={t(invited ? "invitation.title" : "invitation.any")}>
        {isUnreachable(lookup.error) ? (
          <ErrorAlert error={lookup.error} />
        ) : token === null || lookup.isError ? (
          <Stack>
            <Text role="alert">{t("errors.InvalidLink")}</Text>
            <Anchor component={Link} to="/">
              {t(account ? "join.open" : "invitation.toLogin")}
            </Anchor>
          </Stack>
        ) : (
          <Loader size="sm" aria-label={t("invitation.any")} />
        )}
      </PublicPage>
    );
  }

  const onAccept = (entered: { name: string; password: string }) =>
    accept.mutate(
      { token, ...entered },
      {
        onSuccess: () => {
          void navigate("/", { replace: true });
          if (farm) {
            sayJoined(farm.name);
          }
        },
      },
    );
  if (farm === null) {
    return (
      <PublicPage title={t("invitation.title")}>
        <NewAccountForm
          email={invited.email}
          error={accept.error}
          pending={accept.isPending}
          onAccept={onAccept}
        />
      </PublicPage>
    );
  }
  if (account?.name === null) {
    return <NamePage email={account.email} />;
  }
  if (loggingIn) {
    return <LoginPage />;
  }
  return (
    <PublicPage title={t("join.title", { farm: nameOf(farm.name) })}>
      {account ? (
        <JoinWithAccount
          farm={farm}
          email={invited.email}
          token={token}
          account={account}
          onJoined={(joined) => {
            void navigate(farmPath(joined.id, "/"), { replace: true });
            sayJoined(joined.name);
          }}
        />
      ) : (
        <JoinWithNewAccount
          farm={farm}
          email={invited.email}
          error={accept.error}
          pending={accept.isPending}
          onAccept={onAccept}
        />
      )}
    </PublicPage>
  );
}
