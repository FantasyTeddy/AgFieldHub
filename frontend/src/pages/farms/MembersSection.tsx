import { Badge, Button, NativeSelect, Text, Title } from "@mantine/core";
import { IconUserPlus } from "@tabler/icons-react";
import { useQuery, useSuspenseQuery } from "@tanstack/react-query";
import { useEffect, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  farmInvitationsQuery,
  type NewFarmInvitation,
} from "../../api/farmInvitations.ts";
import {
  membersQuery,
  useChangeMember,
  useFarmName,
  type Farm,
  type FarmMember,
  type FarmRole,
} from "../../api/farms.ts";
import {
  ConfirmButton,
  ConfirmDialog,
  type Question,
} from "../../components/ConfirmButton.tsx";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { WindowSection } from "../../layout/AppWindow.tsx";
import {
  FarmInvitationLink,
  FarmInvitationRow,
  InviteToFarmForm,
} from "./FarmInvitations.tsx";
import classes from "./MembersSection.module.css";

/** What the dialog says before a role changes (FRM-02). */
function useRoleQuestion(): (
  member: FarmMember,
  role: FarmRole,
) => Omit<Question, "onConfirm"> & { action: string } {
  const { t } = useTranslation();
  return (member, role) => {
    const name = member.name ?? member.email;
    if (role === "Owner") {
      return {
        title: t("farm.members.makeOwner.title", { name }),
        summary: t("farm.members.makeOwner.summary", { name }),
        highlight: { title: t("farm.members.makeOwner.highlight") },
        action: t("farm.members.makeOwner.action"),
      };
    }
    return member.isYou
      ? {
          title: t("farm.members.giveUp.title"),
          summary: t("farm.members.giveUp.summary"),
          highlight: { title: t("farm.members.giveUp.highlight") },
          action: t("farm.members.giveUp.action"),
        }
      : {
          title: t("farm.members.makeMember.title", { name }),
          summary: t("farm.members.makeMember.summary", { name }),
          details: t("farm.members.makeMember.details", { name }),
          action: t("farm.members.makeMember.action"),
        };
  };
}

/** The role of a member as a list. Choosing another one asks first; until then, the list keeps the present one. */
function RoleSelect({
  member,
  onChange,
}: {
  member: FarmMember;
  onChange: (role: FarmRole) => Promise<unknown>;
}) {
  const { t } = useTranslation();
  const question = useRoleQuestion();
  const [open, setOpen] = useState(false);
  // Kept apart from the present role: while the dialog closes, that has changed already.
  const [asked, setAsked] = useState<FarmRole>("Owner");
  return (
    <>
      <NativeSelect
        className={classes.role}
        aria-label={t("farm.members.roleOf", {
          name: member.name ?? member.email,
        })}
        value={member.role}
        onChange={() => {
          setAsked(member.role === "Owner" ? "Member" : "Owner");
          setOpen(true);
        }}
        data={[
          { value: "Owner", label: t("farm.members.owner") },
          { value: "Member", label: t("farm.members.member") },
        ]}
      />
      <ConfirmDialog
        opened={open}
        onClose={() => setOpen(false)}
        {...question(member, asked)}
        onConfirm={() => onChange(asked)}
      />
    </>
  );
}

function MemberRow({
  member,
  editable,
  onlyOwner,
  onChange,
}: {
  member: FarmMember;
  editable: boolean;
  onlyOwner: boolean;
  onChange: (role: FarmRole | null) => Promise<unknown>;
}) {
  const { t } = useTranslation();
  const nameId = useId();
  const name = member.name ?? member.email;
  return (
    <li className={classes.member}>
      <span className={classes.who}>
        <span id={nameId} className={classes.name}>
          {name}
        </span>
        {member.isYou && (
          <span className={classes.dim}> {t("farm.members.you")}</span>
        )}
        {/* Only owners are told, because such an owner does not count as the last one. */}
        {(member.account === "Disabled" ||
          member.account === "DeletionScheduled") && (
          <Badge variant="light" color="gray" component="span" ml={8} tt="none">
            {t(
              member.account === "Disabled"
                ? "farm.members.disabled"
                : "farm.members.deletionScheduled",
            )}
          </Badge>
        )}
        {member.name !== null && (
          <span className={classes.email}>{member.email}</span>
        )}
      </span>
      {editable && !(member.isYou && onlyOwner) ? (
        <RoleSelect member={member} onChange={onChange} />
      ) : (
        <Badge
          variant="light"
          color={member.role === "Owner" ? undefined : "gray"}
          component="span"
        >
          {t(
            member.role === "Owner"
              ? "farm.members.owner"
              : "farm.members.member",
          )}
        </Badge>
      )}
      {editable && !member.isYou && (
        <ConfirmButton
          label={t("farm.members.remove.button")}
          describedBy={nameId}
          color="red"
          title={t("farm.members.remove.title", { name })}
          summary={t("farm.members.remove.summary", { name })}
          highlight={{ title: t("farm.members.remove.highlight") }}
          details={t("farm.members.remove.details", { name })}
          action={t("farm.members.remove.action")}
          onConfirm={() => onChange(null)}
        />
      )}
    </li>
  );
}

/**
 * Who belongs to the farm. Owners change roles, remove members (FRM-02, FRM-04) and invite others (FRM-03): the form opens above
 * the list, and the open invitations are at its top.
 */
export function MembersSection({ farm }: { farm: Farm }) {
  const { t } = useTranslation();
  const { data: members } = useSuspenseQuery(membersQuery(farm.id));
  const change = useChangeMember(farm.id);
  const heading = useRef<HTMLHeadingElement>(null);
  const isOwner = farm.role === "Owner";
  const onlyOwner = isOnlyOwner(farm, members);
  const lockedOwners = members.filter(
    ({ role, isYou }) => role === "Owner" && !isYou,
  ).length;
  const { data: invitations, error: invitationsError } = useQuery({
    ...farmInvitationsQuery(farm.id),
    enabled: isOwner,
  });
  const [inviting, setInviting] = useState(false);
  const [link, setLink] = useState<NewFarmInvitation | null>(null);
  const [cancelled, setCancelled] = useState(false);
  const changed = !change.isIdle || cancelled;
  useEffect(() => {
    // A change can remove the list or button that had the focus, together with its dialog.
    if (changed && document.activeElement === document.body) {
      heading.current?.focus();
    }
  }, [changed, isOwner, members, invitations]);
  return (
    <section aria-labelledby="members-title">
      <div className={classes.top}>
        <Title
          order={2}
          id="members-title"
          ref={heading}
          tabIndex={-1}
          fz="lg"
          className={classes.heading}
        >
          {t("farm.members.title")}
        </Title>
        {isOwner && invitations && (
          <Button
            variant={inviting ? "default" : "filled"}
            leftSection={
              inviting ? undefined : <IconUserPlus size={18} aria-hidden />
            }
            onClick={() => {
              setInviting(!inviting);
              setLink(null);
            }}
          >
            {t(inviting ? "app.cancel" : "farm.invitations.invite")}
          </Button>
        )}
      </div>
      {isOwner && invitations && (inviting || link) && (
        <div className={classes.invite}>
          {inviting ? (
            <InviteToFarmForm
              farm={farm}
              newAccounts={invitations.newAccounts}
              onInvited={(invited) => {
                setInviting(false);
                setLink(invited);
              }}
            />
          ) : (
            link && (
              <FarmInvitationLink
                farmId={farm.id}
                invitation={link}
                byEmail={invitations.byEmail}
                onChange={setLink}
                onClose={() => setLink(null)}
              />
            )
          )}
        </div>
      )}
      <ErrorAlert error={change.error} />
      {isOwner && <LoadError error={invitationsError} />}
      <ul className={classes.list} aria-labelledby="members-title">
        {isOwner &&
          invitations?.invitations.map((invitation) => (
            <FarmInvitationRow
              key={invitation.id}
              farmId={farm.id}
              invitation={invitation}
              byEmail={invitations.byEmail}
              onNewLink={(renewed) => {
                setInviting(false);
                setLink(renewed);
              }}
              onCancelled={() => {
                setCancelled(true);
                if (link?.invitation.id === invitation.id) {
                  setLink(null);
                }
              }}
            />
          ))}
        {members.map((member) => (
          <MemberRow
            key={member.userId}
            member={member}
            editable={isOwner}
            onlyOwner={onlyOwner}
            onChange={(role) => change.mutateAsync({ member, role })}
          />
        ))}
      </ul>
      <div className={classes.notes}>
        <Text inherit c="dimmed">
          {t("farm.members.rights")}
        </Text>
        {onlyOwner && members.length > 1 && (
          <Text inherit>
            {lockedOwners > 0
              ? t("farm.members.otherOwnersLocked", { count: lockedOwners })
              : t("farm.members.onlyOwner")}
          </Text>
        )}
      </div>
    </section>
  );
}

/** Whether no other owner can log in: the farm needs one who can (FRM-02). */
function isOnlyOwner(farm: Farm, members: FarmMember[]) {
  return (
    farm.role === "Owner" &&
    !members.some(
      ({ role, isYou, account }) =>
        role === "Owner" && !isYou && account === "Active",
    )
  );
}

/** Leaving the farm (FRM-04). A farm keeps an owner who can log in, so the only one cannot leave. */
export function LeaveSection({ farm }: { farm: Farm }) {
  const { t } = useTranslation();
  const nameOf = useFarmName();
  const { data: members } = useSuspenseQuery(membersQuery(farm.id));
  const change = useChangeMember(farm.id);
  const you = members.find(({ isYou }) => isYou);
  if (you === undefined) {
    return null;
  }
  if (isOnlyOwner(farm, members)) {
    // Someone who has just become the only owner sees why leaving was refused.
    return <ErrorAlert error={change.error} />;
  }
  return (
    <WindowSection
      title={t("farm.members.leave.action")}
      help={t("farm.members.leave.help")}
    >
      <ErrorAlert error={change.error} />
      <ConfirmButton
        label={t("farm.members.leave.action")}
        color="red"
        title={t("farm.members.leave.title", { farm: nameOf(farm.name) })}
        summary={t("farm.members.leave.summary")}
        highlight={{ title: t("farm.members.leave.highlight") }}
        details={t("farm.members.leave.details")}
        onConfirm={() => change.mutateAsync({ member: you, role: null })}
      />
    </WindowSection>
  );
}
