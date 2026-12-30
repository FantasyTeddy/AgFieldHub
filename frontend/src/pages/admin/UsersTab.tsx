import {
  Badge,
  Button,
  Checkbox,
  Group,
  Pagination,
  Radio,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { IconSearch, IconUserPlus } from "@tabler/icons-react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useDebouncedValue } from "@mantine/hooks";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  adminUsersQuery,
  invitationsQuery,
  settingsQuery,
  useCancelInvitation,
  useInvite,
  useRenewInvitation,
  useSetOwnersInvite,
  useSetRegistration,
  type AdminUser,
  type InvitationInfo,
  type NewInvitation,
} from "../../api/admin.ts";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import {
  emailProblems,
  useFormErrors,
} from "../../components/useFormErrors.ts";
import { LinkCard } from "../../components/LinkCard.tsx";
import { Loading } from "../../components/Loading.tsx";
import { useFormat } from "../../i18n/format.ts";
import { WindowSection } from "../../layout/AppWindow.tsx";
import { useTabTitle } from "../../layout/windows.ts";
import classes from "./Admin.module.css";
import { UserBadges } from "./UserPage.tsx";
import type { UsersView } from "./usersView.ts";

/** An account in the list, with the way to its page. */
function UserRow({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  return (
    <li className={classes.user}>
      <span className={classes.labels}>
        <span className={classes.email}>
          {user.name ?? user.email}
          <UserBadges user={user} />
        </span>
        <span className={classes.status}>
          {user.name === null ? t("admin.users.noName") : user.email}
        </span>
      </span>
      <span className={classes.count}>
        {t("admin.users.devices", { count: user.devices })}
      </span>
      <span className={classes.count}>
        {t("admin.users.fields", { count: user.fields })}
      </span>
      <Button
        variant="default"
        component={Link}
        to={`/admin/users/${user.id}`}
        aria-label={t("admin.users.manageOf", { email: user.email })}
      >
        {t("admin.users.manage")}
      </Button>
    </li>
  );
}

/** A new invitation, or a new link for one: sent, or shown once to pass on. */
function InvitationLink({
  invitation,
  onChange,
  onClose,
}: {
  invitation: NewInvitation;
  onChange: (invitation: NewInvitation) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const renew = useRenewInvitation(invitation.invitation.id);
  const email = invitation.invitation.email;
  const emailConfigured =
    useQuery(settingsQuery).data?.emailConfigured ?? false;
  return (
    <LinkCard
      title={t("admin.invitations.invitedTitle", { email })}
      what={t("admin.link.invitationSent")}
      recipient={email}
      notice={t(
        emailConfigured ? "admin.link.shown" : "admin.link.invitationNotSent",
        { email },
      )}
      link={{
        link: invitation.link,
        expiresAt: invitation.invitation.expiresAt,
        sent: invitation.sent,
        sendError: invitation.sendError,
      }}
      showingLink={renew.isPending}
      onShowLink={() => renew.mutate(false, { onSuccess: onChange })}
      onClose={onClose}
    />
  );
}

/** The form to invite someone by email address (ACC-02, ACC-05). */
function InviteForm({
  onInvited,
}: {
  onInvited: (invitation: NewInvitation) => void;
}) {
  const { t } = useTranslation();
  const invite = useInvite();
  const errors = useFormErrors(invite.error, { email: emailProblems });
  const [email, setEmail] = useState("");
  const input = useRef<HTMLInputElement>(null);
  // The form opens with a button; the user goes on in it.
  useEffect(() => input.current?.focus(), []);
  function submit(event: FormEvent) {
    event.preventDefault();
    invite.mutate(email, {
      onSuccess: (invitation) => {
        setEmail("");
        onInvited(invitation);
      },
    });
  }
  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="xs">
        <ErrorAlert error={errors.form} />
        <Group align="end" gap="xs">
          <TextInput
            ref={input}
            label={t("admin.invitations.email")}
            {...errors.at("email")}
            type="email"
            autoComplete="off"
            required
            value={email}
            onChange={(event) => setEmail(event.currentTarget.value)}
            style={{ flex: "1 1 240px" }}
          />
          <Button type="submit" loading={invite.isPending}>
            {t("admin.invitations.create")}
          </Button>
        </Group>
        <Text size="sm" c="dimmed">
          {t("admin.invitations.help")}
        </Text>
      </Stack>
    </form>
  );
}

/**
 * An open invitation: sent again or shown as a link with email set up, a new link to pass on without; or cancelled.
 */
function InvitationRow({
  invitation,
  emailConfigured,
  onNewLink,
}: {
  invitation: InvitationInfo;
  emailConfigured: boolean;
  onNewLink: (invitation: NewInvitation) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const renew = useRenewInvitation(invitation.id);
  const cancel = useCancelInvitation(invitation.id);
  const linkLabel = emailConfigured
    ? t("admin.invitations.showLink")
    : t("admin.invitations.newLink");
  return (
    <li className={classes.invitation}>
      <span className={classes.labels}>
        <span className={classes.email}>
          {invitation.email}
          <Badge variant="light" color="gray" component="span">
            {t("admin.users.invited")}
          </Badge>
        </span>
        <span className={classes.status}>
          {invitation.expired
            ? t("admin.invitations.expired")
            : t("admin.invitations.validUntil", {
                date: format.dateTime(invitation.expiresAt),
              })}
        </span>
        <ErrorAlert error={renew.error ?? cancel.error} />
      </span>
      <Group gap={4} className={classes.actions}>
        {emailConfigured && (
          <Button
            variant="default"
            loading={renew.isPending && renew.variables}
            onClick={() => renew.mutate(true, { onSuccess: onNewLink })}
            aria-label={`${t("admin.invitations.sendAgain")}: ${invitation.email}`}
          >
            {t("admin.invitations.sendAgain")}
          </Button>
        )}
        <Button
          variant="default"
          loading={renew.isPending && !renew.variables}
          onClick={() => renew.mutate(false, { onSuccess: onNewLink })}
          aria-label={`${linkLabel}: ${invitation.email}`}
        >
          {linkLabel}
        </Button>
        <Button
          variant="outline"
          color="red"
          loading={cancel.isPending}
          onClick={() => cancel.mutate()}
          aria-label={`${t("admin.invitations.cancel")}: ${invitation.email}`}
        >
          {t("admin.invitations.cancel")}
        </Button>
      </Group>
    </li>
  );
}

/** Who can create an account (ACC-02), below the accounts. The choice is saved at once. */
function RegistrationSection() {
  const { t } = useTranslation();
  const { data: settings, error } = useQuery(settingsQuery);
  const setRegistration = useSetRegistration();
  const setOwnersInvite = useSetOwnersInvite();
  if (!settings) {
    return <LoadError error={error} />;
  }
  return (
    <WindowSection title={t("admin.registration.title")}>
      <Stack gap="sm">
        <ErrorAlert error={setRegistration.error ?? setOwnersInvite.error} />
        <Radio.Group
          aria-label={t("admin.registration.title")}
          value={settings.registrationOpen ? "open" : "invitation"}
          onChange={(value) => setRegistration.mutate(value === "open")}
        >
          <Stack gap="xs">
            <Radio
              value="invitation"
              label={t("admin.registration.invitationOnly")}
              disabled={setRegistration.isPending}
            />
            {/* While anyone can sign up, invited people can too. */}
            <Checkbox
              ml={32}
              checked={
                settings.registrationOpen || settings.ownersInviteNewAccounts
              }
              onChange={(event) =>
                setOwnersInvite.mutate(event.currentTarget.checked)
              }
              label={t("admin.registration.ownersInvite")}
              description={t("admin.registration.ownersInviteHelp")}
              disabled={settings.registrationOpen || setOwnersInvite.isPending}
            />
            <Radio
              value="open"
              label={t("admin.registration.open")}
              description={t("admin.registration.openHelp")}
              disabled={setRegistration.isPending}
            />
          </Stack>
        </Radio.Group>
        {settings.registrationOpen && !settings.emailConfigured && (
          <Text size="sm" c="dimmed">
            {t("admin.registration.unchecked")}
          </Text>
        )}
      </Stack>
    </WindowSection>
  );
}

/**
 * The accounts and open invitations, searched by name or address and in pages. Open invitations come first,
 * below the invitation form, so that a new one appears where it was made.
 */
export function UsersTab({
  view,
  onView,
}: {
  view: UsersView;
  onView: (view: UsersView) => void;
}) {
  const { t } = useTranslation();
  const { search, page } = view;
  useTabTitle(t("admin.title"));
  const [query] = useDebouncedValue(search.trim(), 300);
  const users = useQuery({
    ...adminUsersQuery(query, page),
    placeholderData: keepPreviousData,
  });
  const invitations = useQuery({
    ...invitationsQuery(query),
    placeholderData: keepPreviousData,
  });
  const settings = useQuery(settingsQuery);
  const [inviting, setInviting] = useState(false);
  const [link, setLink] = useState<NewInvitation | null>(null);
  const shownInvitations = page === 1 ? (invitations.data ?? []) : [];
  const pages = users.data
    ? Math.max(1, Math.ceil(users.data.total / users.data.pageSize))
    : 1;
  return (
    <>
      <div className={classes.toolbar}>
        <TextInput
          aria-label={t("admin.users.search")}
          placeholder={t("admin.users.search")}
          type="search"
          leftSection={<IconSearch size={16} aria-hidden />}
          value={search}
          onChange={(event) =>
            onView({ search: event.currentTarget.value, page: 1 })
          }
          className={classes.search}
        />
        <Button
          leftSection={<IconUserPlus size={18} aria-hidden />}
          onClick={() => setInviting(!inviting)}
          aria-expanded={inviting}
        >
          {t("admin.invitations.invite")}
        </Button>
      </div>
      {(inviting || link) && (
        <div className={classes.invite}>
          <Stack gap="md">
            {inviting && <InviteForm onInvited={setLink} />}
            {link && (
              <InvitationLink
                invitation={link}
                onChange={setLink}
                onClose={() => setLink(null)}
              />
            )}
          </Stack>
        </div>
      )}
      <LoadError error={users.error ?? invitations.error} />
      {users.data === undefined ? (
        <Loading />
      ) : users.data.total === 0 && shownInvitations.length === 0 ? (
        <Text c="dimmed">{t("admin.users.noMatch")}</Text>
      ) : (
        <ul className={classes.list} aria-label={t("admin.users.title")}>
          {shownInvitations.map((invitation) => (
            <InvitationRow
              key={invitation.id}
              invitation={invitation}
              emailConfigured={settings.data?.emailConfigured ?? false}
              onNewLink={setLink}
            />
          ))}
          {users.data.users.map((user) => (
            <UserRow key={user.id} user={user} />
          ))}
        </ul>
      )}
      {pages > 1 && (
        <Group justify="center" mt="md">
          <Pagination
            total={pages}
            value={page}
            onChange={(next) => onView({ search, page: next })}
            size="sm"
            aria-label={t("admin.users.pages")}
            getControlProps={(control) =>
              control === "previous"
                ? { "aria-label": t("admin.users.previous") }
                : control === "next"
                  ? { "aria-label": t("admin.users.next") }
                  : {}
            }
            getItemProps={(item) => ({
              "aria-label": t("admin.users.page", { page: item }),
            })}
          />
        </Group>
      )}
      <Text size="sm" c="dimmed" my="lg">
        {t("admin.intro")}
      </Text>
      <div className={classes.below}>
        <RegistrationSection />
      </div>
    </>
  );
}
