import {
  Badge,
  Button,
  Group,
  Stack,
  Tabs,
  Text,
  ThemeIcon,
} from "@mantine/core";
import { IconChevronDown, IconUser } from "@tabler/icons-react";
import { useSuspenseQuery } from "@tanstack/react-query";
import { useId, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  adminUsersQuery,
  useCreateResetLink,
  useSetAdmin,
  useSetDisabled,
  type AdminUser,
  type LinkInfo,
} from "../../api/admin.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { LinkCard } from "../../components/LinkCard.tsx";
import { Page } from "../../components/Page.tsx";
import { Panel } from "../../components/Panel.tsx";
import { useFormat } from "../../i18n/format.ts";
import classes from "./AdminPage.module.css";

/** What an admin can do with another account: the role, a reset link, disabling (ACC-03, ACC-05, ACC-07). */
function UserActions({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const setAdmin = useSetAdmin(user.id);
  const setDisabled = useSetDisabled(user.id);
  const createLink = useCreateResetLink(user.id);
  const [link, setLink] = useState<LinkInfo | null>(null);
  const error = setAdmin.error ?? setDisabled.error ?? createLink.error;

  if (user.isYou) {
    return <Text size="sm">{t("admin.users.own")}</Text>;
  }

  return (
    <Stack gap="sm">
      <ErrorAlert error={error} />
      {user.disabledAt && (
        <Text size="sm">{t("admin.users.disabledNote")}</Text>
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
            loading={createLink.isPending}
            onClick={() => createLink.mutate(undefined, { onSuccess: setLink })}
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
      </Group>
      {!user.isAdmin && (
        <Text size="sm" c="dimmed">
          {t("admin.users.adminHelp")}
        </Text>
      )}
      {link && (
        <LinkCard
          title={t("admin.link.resetTitle", { email: user.email })}
          recipient={user.email}
          link={link}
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
            </span>
            <span className={classes.status}>
              {t("admin.users.since", { date: format.date(user.createdAt) })}
              {" · "}
              {t("admin.users.devices", { count: user.devices })}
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

function UsersTab() {
  const { t } = useTranslation();
  const { data: users } = useSuspenseQuery(adminUsersQuery);
  const [open, setOpen] = useState<string | null>(null);
  return (
    <Panel title={t("admin.users.title")}>
      <ul className={classes.list} aria-label={t("admin.users.title")}>
        {users.map((user) => (
          <UserRow
            key={user.id}
            user={user}
            open={open === user.id}
            onToggle={() => setOpen(open === user.id ? null : user.id)}
          />
        ))}
      </ul>
    </Panel>
  );
}

/**
 * The admin area (ACC-07), in tabs (user's choice, M4). Admins see accounts and the server, never other users' fields
 * (ACC-03).
 */
export function AdminPage() {
  const { t } = useTranslation();
  return (
    <Page title={t("admin.title")} description={t("admin.intro")}>
      <Tabs defaultValue="users" keepMounted={false}>
        <Tabs.List mb="lg">
          <Tabs.Tab value="users">{t("admin.tabs.users")}</Tabs.Tab>
        </Tabs.List>
        <Tabs.Panel value="users">
          <UsersTab />
        </Tabs.Panel>
      </Tabs>
    </Page>
  );
}
