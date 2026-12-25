import {
  Badge,
  Button,
  Group,
  NumberInput,
  Pagination,
  Radio,
  Stack,
  Tabs,
  Text,
  TextInput,
  ThemeIcon,
  Title,
} from "@mantine/core";
import {
  IconAlertTriangle,
  IconChevronDown,
  IconMailForward,
  IconSearch,
  IconUser,
  IconUserPlus,
} from "@tabler/icons-react";
import {
  keepPreviousData,
  useQuery,
  useSuspenseQuery,
} from "@tanstack/react-query";
import { useDebouncedValue } from "@mantine/hooks";
import { Loading } from "../../components/Loading.tsx";
import { useId, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router";
import {
  adminUsersQuery,
  invitationsQuery,
  settingsQuery,
  useBackupProblem,
  useCancelInvitation,
  useCreateResetLink,
  useInvite,
  useRenewInvitation,
  useSetRegistration,
  useSetLogRetention,
  useSetServerAddress,
  type InvitationInfo,
  type NewInvitation,
  useSetAdmin,
  useSetDeletion,
  useSetDisabled,
  type AdminUser,
  type LinkInfo,
} from "../../api/admin.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { useErrorText } from "../../components/useErrorText.ts";
import { LinkCard } from "../../components/LinkCard.tsx";
import { Page } from "../../components/Page.tsx";
import { Panel } from "../../components/Panel.tsx";
import { useFormat } from "../../i18n/format.ts";
import classes from "./AdminPage.module.css";
import { AboutTab } from "./AboutTab.tsx";
import { BackupsTab } from "./BackupsTab.tsx";
import { EmailSettingsSection } from "./EmailSettings.tsx";
import { TextsTab } from "./TextsTab.tsx";

/** What an admin can do with another account: the role, a reset link, disabling (ACC-03, ACC-05, ACC-07). */
function UserActions({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const setAdmin = useSetAdmin(user.id);
  const setDisabled = useSetDisabled(user.id);
  const setDeletion = useSetDeletion(user.id);
  const createLink = useCreateResetLink(user.id);
  const format = useFormat();
  const [link, setLink] = useState<LinkInfo | null>(null);
  const error =
    setAdmin.error ??
    setDisabled.error ??
    setDeletion.error ??
    createLink.error;

  if (user.isYou) {
    return <Text size="sm">{t("admin.users.own")}</Text>;
  }

  return (
    <Stack gap="sm">
      <ErrorAlert error={error} />
      {user.disabledAt && (
        <Text size="sm">{t("admin.users.disabledNote")}</Text>
      )}
      {user.deletionDueAt && (
        <Text size="sm">
          {t("admin.users.deletionNote", {
            date: format.date(user.deletionDueAt),
          })}
        </Text>
      )}
      <Group gap="xs" className={classes.actions}>
        <Button
          variant="default"
          loading={setAdmin.isPending}
          onClick={() => setAdmin.mutate(!user.isAdmin)}
        >
          {user.isAdmin
            ? t("admin.users.removeAdmin")
            : t("admin.users.makeAdmin")}
        </Button>
        {!user.disabledAt && (
          <Button
            variant="default"
            loading={createLink.isPending && link === null}
            onClick={() => createLink.mutate(true, { onSuccess: setLink })}
          >
            {t("admin.users.resetLink")}
          </Button>
        )}
        {user.disabledAt ? (
          <Button
            variant="default"
            loading={setDisabled.isPending}
            onClick={() => setDisabled.mutate(false)}
          >
            {t("admin.users.enable")}
          </Button>
        ) : (
          <ConfirmButton
            label={t("admin.users.disable")}
            title={t("admin.users.disableTitle", { email: user.email })}
            summary={t("admin.users.disableSummary")}
            highlight={{ title: t("admin.users.disableHighlight") }}
            details={t("admin.users.disableDetails")}
            onConfirm={() => setDisabled.mutateAsync(true)}
          />
        )}
        {user.deletionDueAt ? (
          <Button
            variant="default"
            loading={setDeletion.isPending}
            onClick={() => setDeletion.mutate(false)}
          >
            {t("admin.users.cancelDeletion")}
          </Button>
        ) : (
          <ConfirmButton
            label={t("admin.users.delete")}
            title={t("admin.users.deleteTitle", { email: user.email })}
            summary={t("admin.users.deleteSummary")}
            highlight={{ title: t("admin.users.deleteHighlight") }}
            details={t("admin.users.deleteDetails")}
            color="red.9"
            onConfirm={() => setDeletion.mutateAsync(true)}
          />
        )}
      </Group>
      {!user.isAdmin && (
        <Text size="sm" c="dimmed">
          {t("admin.users.adminHelp")}
        </Text>
      )}
      {link && (
        <LinkCard
          title={t("admin.link.resetTitle", { email: user.email })}
          what={t("admin.link.resetSent")}
          recipient={user.email}
          notice={t("admin.link.notSent", { email: user.email })}
          link={link}
          showingLink={createLink.isPending}
          onShowLink={() => createLink.mutate(false, { onSuccess: setLink })}
          onClose={() => setLink(null)}
        />
      )}
    </Stack>
  );
}

/** An account as a row that opens in place, like a device on the devices page. */
function UserRow({
  user,
  open,
  onToggle,
}: {
  user: AdminUser;
  open: boolean;
  onToggle: () => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const bodyId = useId();
  return (
    <li className={classes.user}>
      <h3 className={classes.heading}>
        <button
          type="button"
          className={classes.toggle}
          aria-expanded={open}
          aria-controls={open ? bodyId : undefined}
          onClick={onToggle}
        >
          <ThemeIcon
            variant="light"
            color={user.disabledAt ? "gray" : "blue"}
            size={40}
            radius="sm"
            component="span"
            aria-hidden
          >
            <IconUser size={22} />
          </ThemeIcon>
          <span className={classes.labels}>
            <span className={classes.email}>
              {user.email}
              {user.isYou && (
                <Badge variant="light" color="gray" component="span">
                  {t("admin.users.you")}
                </Badge>
              )}
              {user.isAdmin && (
                <Badge variant="light" component="span">
                  {t("admin.users.admin")}
                </Badge>
              )}
              {user.disabledAt && (
                <Badge variant="light" color="red" component="span">
                  {t("admin.users.disabled")}
                </Badge>
              )}
              {user.deletionDueAt && (
                <Badge variant="light" color="red" component="span">
                  {t("admin.users.deletion", {
                    date: format.date(user.deletionDueAt),
                  })}
                </Badge>
              )}
              {user.confirmationPending && (
                <Badge variant="light" color="orange" component="span">
                  {t("admin.users.notConfirmed")}
                </Badge>
              )}
            </span>
            <span className={classes.status}>
              {t("admin.users.since", { date: format.date(user.createdAt) })}
              {" · "}
              {t("admin.users.devices", { count: user.devices })}
              {" · "}
              {t("admin.users.fields", { count: user.fields })}
            </span>
          </span>
          <IconChevronDown size={18} aria-hidden className={classes.chevron} />
        </button>
      </h3>
      {open && (
        <div id={bodyId} className={classes.body}>
          <UserActions user={user} />
        </div>
      )}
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
  return (
    <LinkCard
      title={t("admin.invitations.invitedTitle", { email })}
      what={t("admin.link.invitationSent")}
      recipient={email}
      notice={t("admin.link.invitationNotSent", { email })}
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
  const [email, setEmail] = useState("");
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
        <ErrorAlert error={invite.error} />
        <Group align="end" gap="xs">
          <TextInput
            label={t("admin.invitations.email")}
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
      <ThemeIcon
        variant="light"
        color={invitation.expired ? "gray" : "blue"}
        size={40}
        radius="sm"
        component="span"
        aria-hidden
      >
        <IconMailForward size={22} />
      </ThemeIcon>
      <span className={classes.labels}>
        <span className={classes.email}>
          {invitation.email}
          <Badge variant="light" color="blue" component="span">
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
            variant="subtle"
            size="compact-sm"
            loading={renew.isPending && renew.variables}
            onClick={() => renew.mutate(true, { onSuccess: onNewLink })}
            aria-label={`${t("admin.invitations.sendAgain")}: ${invitation.email}`}
          >
            {t("admin.invitations.sendAgain")}
          </Button>
        )}
        <Button
          variant="subtle"
          size="compact-sm"
          loading={renew.isPending && !renew.variables}
          onClick={() => renew.mutate(false, { onSuccess: onNewLink })}
          aria-label={`${linkLabel}: ${invitation.email}`}
        >
          {linkLabel}
        </Button>
        <Button
          variant="subtle"
          size="compact-sm"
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

/**
 * The accounts and open invitations, searched by address and in pages (user's choices, M4). Open invitations come first,
 * below the invitation form, so that a new one appears where it was made.
 */
function UsersTab() {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const [query] = useDebouncedValue(search.trim(), 300);
  const [page, setPage] = useState(1);
  const users = useQuery({
    ...adminUsersQuery(query, page),
    placeholderData: keepPreviousData,
  });
  const invitations = useQuery({
    ...invitationsQuery(query),
    placeholderData: keepPreviousData,
  });
  const settings = useQuery(settingsQuery);
  const [open, setOpen] = useState<string | null>(null);
  const [inviting, setInviting] = useState(false);
  const [link, setLink] = useState<NewInvitation | null>(null);
  const shownInvitations = page === 1 ? (invitations.data ?? []) : [];
  const pages = users.data
    ? Math.max(1, Math.ceil(users.data.total / users.data.pageSize))
    : 1;
  return (
    <Stack gap="lg">
      <Panel
        title={t("admin.users.title")}
        action={
          <Button
            leftSection={<IconUserPlus size={18} aria-hidden />}
            onClick={() => setInviting(!inviting)}
            aria-expanded={inviting}
          >
            {t("admin.invitations.invite")}
          </Button>
        }
      >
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
        <div className={classes.search}>
          <TextInput
            label={t("admin.users.search")}
            type="search"
            leftSection={<IconSearch size={16} aria-hidden />}
            value={search}
            onChange={(event) => {
              setSearch(event.currentTarget.value);
              setPage(1);
            }}
          />
        </div>
        <ErrorAlert error={users.error ?? invitations.error} />
        {users.data === undefined ? (
          <Loading />
        ) : users.data.total === 0 && shownInvitations.length === 0 ? (
          <Text p="md" c="dimmed">
            {t("admin.users.noMatch")}
          </Text>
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
              <UserRow
                key={user.id}
                user={user}
                open={open === user.id}
                onToggle={() => setOpen(open === user.id ? null : user.id)}
              />
            ))}
          </ul>
        )}
        {pages > 1 && (
          <Group justify="center" p="md" className={classes.pages}>
            <Pagination
              total={pages}
              value={page}
              onChange={setPage}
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
      </Panel>
    </Stack>
  );
}

/** How long log files are kept (NFR-12): they contain IP addresses. */
function LogRetentionSection({ current }: { current: number }) {
  const { t } = useTranslation();
  const [days, setDays] = useState<number | string>(current);
  const save = useSetLogRetention();
  const errorText = useErrorText();
  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(typeof days === "number" ? days : Number.NaN);
  }
  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="sm">
        <Title order={3}>{t("admin.server.logs.title")}</Title>
        <NumberInput
          label={t("admin.server.logs.label")}
          description={t("admin.server.logs.help")}
          suffix={` ${t("admin.server.logs.days")}`}
          min={1}
          max={30}
          allowDecimal={false}
          allowNegative={false}
          clampBehavior="none"
          value={days}
          onChange={(value) => {
            setDays(value);
            save.reset();
          }}
          error={save.error ? errorText(save.error) : undefined}
          maw={480}
        />
        <Group gap="sm">
          <Button
            type="submit"
            variant="default"
            loading={save.isPending}
            disabled={days === current}
          >
            {t("admin.server.logs.save")}
          </Button>
          {save.isSuccess && (
            <Text size="sm" component="output">
              {t("admin.server.logs.saved")}
            </Text>
          )}
        </Group>
      </Stack>
    </form>
  );
}

/** The address links in mails lead to (ACC-05): taken from the admin's browser, and changeable here. */
function ServerAddressSection({ current }: { current: string }) {
  const { t } = useTranslation();
  const [address, setAddress] = useState(current);
  const save = useSetServerAddress();
  const errorText = useErrorText();
  const id = useId();
  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(address);
  }
  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="sm">
        <Title order={3}>{t("admin.server.address.title")}</Title>
        <TextInput
          label={t("admin.server.address.label")}
          description={t("admin.server.address.help")}
          value={address}
          onChange={(event) => {
            setAddress(event.currentTarget.value);
            save.reset();
          }}
          error={save.error ? errorText(save.error) : undefined}
          type="url"
          autoComplete="url"
          id={id}
          maw={480}
        />
        <Group gap="sm">
          <Button
            type="submit"
            variant="default"
            loading={save.isPending}
            disabled={address.trim() === current}
          >
            {t("admin.server.address.save")}
          </Button>
          {save.isSuccess && (
            <Text size="sm" component="output">
              {t("admin.server.address.saved")}
            </Text>
          )}
        </Group>
      </Stack>
    </form>
  );
}

/** The server settings (ACC-07, ADR-0019). Each choice is saved at once, as in the account settings. */
function ServerTab() {
  const { t } = useTranslation();
  const { data: settings } = useSuspenseQuery(settingsQuery);
  const setRegistration = useSetRegistration();
  return (
    <Panel title={t("admin.server.title")}>
      <Stack gap="sm" p="md">
        <ErrorAlert error={setRegistration.error} />
        <Radio.Group
          label={t("admin.server.accounts")}
          value={settings.registrationOpen ? "open" : "invitation"}
          onChange={(value) => setRegistration.mutate(value === "open")}
        >
          <Stack gap="xs" mt="xs">
            <Radio
              value="invitation"
              label={t("admin.server.invitationOnly")}
              disabled={setRegistration.isPending}
            />
            <Radio
              value="open"
              label={t("admin.server.open")}
              description={t("admin.server.openHelp")}
              disabled={setRegistration.isPending}
            />
          </Stack>
        </Radio.Group>
        {settings.registrationOpen && !settings.emailConfigured && (
          <Text size="sm" c="dimmed">
            {t("admin.server.unchecked")}
          </Text>
        )}
      </Stack>
      <div className={classes.section}>
        <ServerAddressSection current={settings.serverAddress ?? ""} />
      </div>
      <div className={classes.section}>
        <EmailSettingsSection current={settings.email ?? null} />
      </div>
      <div className={classes.section}>
        <LogRetentionSection current={settings.logRetentionDays} />
      </div>
    </Panel>
  );
}

/**
 * The admin area (ACC-07), in tabs (user's choice, M4). Admins see accounts and the server, never other users' fields
 * (ACC-03).
 */
export function AdminPage() {
  const { t } = useTranslation();
  const backupProblem = useBackupProblem();
  // The tab is part of the address, so that the bell can lead to the backups.
  const [params, setParams] = useSearchParams();
  const tab = params.get("tab") ?? "users";
  // The texts stay once opened, hidden by the other tabs: a long text not saved yet must not be lost by a look at them.
  const [textsOpened, setTextsOpened] = useState(tab === "texts");
  if (tab === "texts" && !textsOpened) {
    setTextsOpened(true);
  }
  return (
    <Page title={t("admin.title")} description={t("admin.intro")}>
      <Tabs
        value={tab}
        onChange={(value) =>
          setParams(value && value !== "users" ? { tab: value } : {}, {
            replace: true,
          })
        }
        keepMounted={false}
      >
        <Tabs.List mb="lg">
          <Tabs.Tab value="users">{t("admin.tabs.users")}</Tabs.Tab>
          <Tabs.Tab
            value="backups"
            rightSection={
              backupProblem && (
                <>
                  <IconAlertTriangle
                    size={16}
                    aria-hidden
                    color="var(--mantine-color-orange-filled)"
                  />
                  <span className={classes.visuallyHidden}>
                    {`, ${t("admin.tabs.attention")}`}
                  </span>
                </>
              )
            }
          >
            {t("admin.tabs.backups")}
          </Tabs.Tab>
          <Tabs.Tab value="server">{t("admin.tabs.server")}</Tabs.Tab>
          <Tabs.Tab value="texts">{t("admin.tabs.texts")}</Tabs.Tab>
          <Tabs.Tab value="about">{t("admin.tabs.about")}</Tabs.Tab>
        </Tabs.List>
        <Tabs.Panel value="users">
          <UsersTab />
        </Tabs.Panel>
        <Tabs.Panel value="backups">
          <BackupsTab />
        </Tabs.Panel>
        <Tabs.Panel value="server">
          <ServerTab />
        </Tabs.Panel>
        <Tabs.Panel value="texts" keepMounted={textsOpened}>
          <TextsTab />
        </Tabs.Panel>
        <Tabs.Panel value="about">
          <AboutTab />
        </Tabs.Panel>
      </Tabs>
    </Page>
  );
}
