import {
  Badge,
  Button,
  Group,
  NativeSelect,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  useCancelFarmInvitation,
  useInviteToFarm,
  useRenewFarmInvitation,
  type FarmInvitation,
  type NewFarmInvitation,
} from "../../api/farmInvitations.ts";
import type { Farm, FarmRole } from "../../api/farms.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { LinkCard } from "../../components/LinkCard.tsx";
import { nameProblems, useFormErrors } from "../../components/useFormErrors.ts";
import { useFormat } from "../../i18n/format.ts";
import { FarmNameInput } from "./FarmNameInput.tsx";
import classes from "./MembersSection.module.css";

/** The form to invite someone by email address (FRM-03). While the farm has no name, it asks for one. */
export function InviteToFarmForm({
  farm,
  newAccounts,
  onInvited,
}: {
  farm: Farm;
  /** Whether people without an account can join with an invitation. */
  newAccounts: boolean;
  onInvited: (invitation: NewFarmInvitation) => void;
}) {
  const { t } = useTranslation();
  const invite = useInviteToFarm(farm.id, onInvited);
  const errors = useFormErrors(invite.error, {
    farmName: nameProblems,
    email: ["InvalidEmail", "AlreadyMember"],
  });
  const [farmName, setFarmName] = useState("");
  const [email, setEmail] = useState("");
  const [role, setRole] = useState<FarmRole>("Member");
  const form = useRef<HTMLFormElement>(null);
  // The form opens with a button; the user goes on in it.
  useEffect(() => form.current?.querySelector("input")?.focus(), []);
  const needsName = farm.name === null;
  function submit(event: FormEvent) {
    event.preventDefault();
    invite.mutate({ email, role, farmName: needsName ? farmName : null });
  }
  return (
    <form
      ref={form}
      onSubmit={submit}
      noValidate
      aria-label={t("farm.invitations.invite")}
    >
      <Stack gap="sm">
        <ErrorAlert error={errors.form} />
        {needsName && (
          <FarmNameInput
            value={farmName}
            onChange={setFarmName}
            problem={errors.at("farmName")}
            help={t("farm.invitations.nameHelp")}
          />
        )}
        <div className={classes.inputs}>
          <TextInput
            className={classes.address}
            label={t("farm.invitations.email")}
            {...errors.at("email")}
            type="email"
            autoComplete="off"
            required
            value={email}
            onChange={(event) => setEmail(event.currentTarget.value)}
          />
          <NativeSelect
            className={classes.role}
            label={t("farm.invitations.role")}
            value={role}
            onChange={(event) =>
              setRole(
                event.currentTarget.value === "Owner" ? "Owner" : "Member",
              )
            }
            data={[
              { value: "Owner", label: t("farm.members.owner") },
              { value: "Member", label: t("farm.members.member") },
            ]}
          />
          <Button
            type="submit"
            className={classes.submit}
            loading={invite.isPending}
          >
            {t("farm.invitations.create")}
          </Button>
        </div>
        <Text size="sm" c="dimmed">
          {t(
            newAccounts ? "farm.invitations.help" : "farm.invitations.helpOff",
          )}
        </Text>
      </Stack>
    </form>
  );
}

/** What became of a new invitation or link: sent, or shown to pass on. */
export function FarmInvitationLink({
  farmId,
  invitation,
  byEmail,
  onChange,
  onClose,
}: {
  farmId: string;
  invitation: NewFarmInvitation;
  byEmail: boolean;
  onChange: (invitation: NewFarmInvitation) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const { id, email, expiresAt } = invitation.invitation;
  const renew = useRenewFarmInvitation(farmId, id);
  const notice = {
    Sent: "farm.invitations.sent",
    Failed: "farm.invitations.failed",
    TooManyMails: "farm.invitations.tooManyMails",
    Link: byEmail ? "admin.link.shown" : "admin.link.invitationNotSent",
  } as const;
  return (
    <Stack gap="sm">
      <ErrorAlert error={renew.error} />
      <LinkCard
        title={t("admin.invitations.invitedTitle", { email })}
        what={t("admin.link.invitationSent")}
        recipient={email}
        notice={t(notice[invitation.delivery], { email })}
        warning={["Failed", "TooManyMails"].includes(invitation.delivery)}
        link={{
          link: invitation.link,
          expiresAt,
          sent: invitation.delivery === "Sent",
          sendError: null,
        }}
        showingLink={renew.isPending}
        onShowLink={() => renew.mutate(false, { onSuccess: onChange })}
        onClose={onClose}
      />
    </Stack>
  );
}

/** An open invitation at the top of the members. */
export function FarmInvitationRow({
  farmId,
  invitation,
  byEmail,
  onNewLink,
  onCancelled,
}: {
  farmId: string;
  invitation: FarmInvitation;
  byEmail: boolean;
  onNewLink: (invitation: NewFarmInvitation) => void;
  onCancelled: () => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const renew = useRenewFarmInvitation(farmId, invitation.id);
  const cancel = useCancelFarmInvitation(farmId, invitation.id, onCancelled);
  const { email } = invitation;
  const role = t(
    invitation.role === "Owner" ? "farm.members.owner" : "farm.members.member",
  );
  return (
    <li className={classes.member}>
      <span className={classes.who}>
        <span className={classes.name}>{email}</span>{" "}
        <Badge variant="light" color="gray" component="span">
          {t("admin.users.invited")}
        </Badge>
        <span className={classes.email}>
          {invitation.linkWorks
            ? t("farm.invitations.validUntil", {
                role,
                date: format.dateTime(invitation.expiresAt),
              })
            : t("farm.invitations.notValid", { role })}
        </span>
        <ErrorAlert error={renew.error ?? cancel.error} />
      </span>
      <Group gap={8} className={classes.actions}>
        {byEmail && (
          <Button
            variant="default"
            loading={renew.isPending && renew.variables}
            onClick={() => renew.mutate(true, { onSuccess: onNewLink })}
            aria-label={`${t("admin.invitations.sendAgain")}: ${email}`}
          >
            {t("admin.invitations.sendAgain")}
          </Button>
        )}
        <Button
          variant="default"
          loading={renew.isPending && !renew.variables}
          onClick={() => renew.mutate(false, { onSuccess: onNewLink })}
          aria-label={`${t("admin.invitations.newLink")}: ${email}`}
        >
          {t("admin.invitations.newLink")}
        </Button>
        <Button
          variant="outline"
          color="red"
          loading={cancel.isPending}
          onClick={() => cancel.mutate()}
          aria-label={`${t("admin.invitations.cancel")}: ${email}`}
        >
          {t("admin.invitations.cancel")}
        </Button>
      </Group>
    </li>
  );
}
