import { Anchor, Button, PasswordInput, Stack, Text } from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import type { InvitedToFarm } from "../api/admin.ts";
import { ApiProblem, type AccountInfo } from "../api/client.ts";
import { useJoinFarm } from "../api/farmInvitations.ts";
import { farmsQuery, useFarmName, type Farm } from "../api/farms.ts";
import { useLogout } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { NameInput } from "../components/NameInput.tsx";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import {
  nameProblems,
  newPasswordProblems,
  useFormErrors,
} from "../components/useFormErrors.ts";
import classes from "./JoinFarm.module.css";

/** Who invites, and as what the person joins. */
function Intro({ farm }: { farm: InvitedToFarm }) {
  const { t } = useTranslation();
  const { inviterName: inviter, role } = farm;
  return (
    <Text>
      {inviter === null
        ? t(role === "Owner" ? "join.asOwner" : "join.asMember")
        : t(role === "Owner" ? "join.byAsOwner" : "join.byAsMember", {
            inviter,
          })}
    </Text>
  );
}

/** The state of the page after "Log in", which shows the login. Going back leads to the form again. */
const logInState = { logIn: true };

/**
 * Joining a farm without being logged in: with a new account, or after logging in (FRM-03). It looks the same whether or not
 * the address has an account, because without email the owner who invites has the link and could otherwise find out.
 */
export function JoinWithNewAccount({
  farm,
  email,
  error,
  pending,
  onAccept,
}: {
  farm: InvitedToFarm;
  email: string;
  error: unknown;
  pending: boolean;
  onAccept: (account: { name: string; password: string }) => void;
}) {
  const { t } = useTranslation();
  const { hash } = useLocation();
  const taken = error instanceof ApiProblem && error.code === "EmailTaken";
  const errors = useFormErrors(taken ? null : error, {
    name: nameProblems,
    password: newPasswordProblems,
  });
  const [name, setName] = useState("");
  const [password, setPassword] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();
    onAccept({ name, password });
  }

  if (!farm.newAccounts) {
    return (
      <Stack>
        <Intro farm={farm} />
        <Text>{t("join.needsAccount")}</Text>
        <Button
          component={Link}
          to={{ hash }}
          state={logInState}
          className={classes.start}
        >
          {t("login.submit")}
        </Button>
      </Stack>
    );
  }
  return (
    <form onSubmit={submit} noValidate>
      <Stack>
        <Intro farm={farm} />
        <Text>
          {t("join.newAccount")}
          <br />
          {/* As text, so that a long address wraps instead of being cut off on a phone. */}
          <Text component="b" fw={650} style={{ overflowWrap: "anywhere" }}>
            {email}
          </Text>
        </Text>
        {taken && <Text role="alert">{t("join.accountExists")}</Text>}
        <ErrorAlert error={errors.form} />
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
          {t("join.create")}
        </Button>
        <Anchor component={Link} to={{ hash }} state={logInState} size="sm">
          {t("join.haveAccount")}
        </Anchor>
      </Stack>
    </form>
  );
}

/**
 * Joining a farm with the account that is logged in. Its address can be another one than the invited: the page shows both
 * first.
 */
export function JoinWithAccount({
  farm,
  email,
  token,
  account,
  onJoined,
}: {
  farm: InvitedToFarm;
  email: string;
  token: string;
  account: AccountInfo;
  onJoined: (farm: Farm) => void;
}) {
  const { t } = useTranslation();
  const nameOf = useFarmName();
  const join = useJoinFarm();
  const logout = useLogout();
  // The page does without them: they only say what stays as it is.
  const { data: farms = [] } = useQuery(farmsQuery);
  const other = account.email.toLowerCase() !== email.toLowerCase();
  const member = farm.alreadyMember && !join.isSuccess;
  return (
    <Stack>
      {member ? <Text>{t("join.alreadyMember")}</Text> : <Intro farm={farm} />}
      <ErrorAlert
        error={member ? logout.error : (join.error ?? logout.error)}
      />
      <div className={classes.account}>
        <Text size="sm" c="dimmed">
          {t(member ? "join.loggedInAs" : "join.with")}
        </Text>
        <Text fw={650}>{account.name}</Text>
        <Text size="sm">{account.email}</Text>
      </div>
      {!member && other && (
        <Text size="sm" style={{ overflowWrap: "anywhere" }}>
          {t("join.sentTo", { email })}
        </Text>
      )}
      {!member && !join.isSuccess && farms.length > 0 && (
        <Text size="sm">
          {farms.length === 1
            ? t("join.farmStays", { farm: nameOf(farms[0].name) })
            : t("join.farmsStay")}
        </Text>
      )}
      {member ? (
        <Button component={Link} to="/" className={classes.start}>
          {t("join.open")}
        </Button>
      ) : (
        <Button
          className={classes.start}
          loading={join.isPending}
          disabled={logout.isPending}
          onClick={() => join.mutate(token, { onSuccess: onJoined })}
        >
          {t("join.submit")}
        </Button>
      )}
      <Anchor
        component="button"
        type="button"
        size="sm"
        disabled={logout.isPending || join.isPending}
        onClick={() => logout.mutate()}
        className={classes.start}
      >
        {t("join.otherAccount")}
      </Anchor>
    </Stack>
  );
}
