import { Badge, Button, Group, Stack, Text } from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  settingsQuery,
  adminUserQuery,
  useCreateResetLink,
  useSetAdmin,
  useSetDeletion,
  useSetDisabled,
  type AdminUser,
  type LinkInfo,
} from "../../api/admin.ts";
import { ApiProblem } from "../../api/client.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { LinkCard } from "../../components/LinkCard.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";
import { WindowSection } from "../../layout/AppWindow.tsx";

/** What sets an account apart: whose it is, its role, and why it cannot be used. */
export function UserBadges({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <>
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
        <Badge variant="light" color="yellow" component="span">
          {t("admin.users.notConfirmed")}
        </Badge>
      )}
    </>
  );
}

/** A link to set a new password, for someone who cannot log in any more (ACC-05). */
function PasswordSection({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const createLink = useCreateResetLink(user.id);
  const [link, setLink] = useState<LinkInfo | null>(null);
  const emailConfigured =
    useQuery(settingsQuery).data?.emailConfigured ?? false;
  return (
    <WindowSection
      level={3}
      title={t("admin.users.password")}
      help={t("admin.users.passwordHelp")}
    >
      <Stack gap="md">
        <ErrorAlert error={createLink.error} />
        <Group>
          <Button
            variant="default"
            loading={createLink.isPending && link === null}
            onClick={() => createLink.mutate(true, { onSuccess: setLink })}
          >
            {t("admin.users.resetLink")}
          </Button>
        </Group>
        {link && (
          <LinkCard
            title={t("admin.link.resetTitle", { email: user.email })}
            what={t("admin.link.resetSent")}
            recipient={user.email}
            notice={t(
              emailConfigured ? "admin.link.shown" : "admin.link.notSent",
              { email: user.email },
            )}
            link={link}
            showingLink={createLink.isPending}
            onShowLink={() => createLink.mutate(false, { onSuccess: setLink })}
            onClose={() => setLink(null)}
          />
        )}
      </Stack>
    </WindowSection>
  );
}

function AdminSection({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const setAdmin = useSetAdmin(user.id);
  return (
    <WindowSection
      level={3}
      title={t("admin.users.admin")}
      help={t("admin.users.adminHelp")}
    >
      <Stack gap="sm" align="flex-start">
        <ErrorAlert error={setAdmin.error} />
        <Button
          variant="default"
          loading={setAdmin.isPending}
          onClick={() => setAdmin.mutate(!user.isAdmin)}
        >
          {user.isAdmin
            ? t("admin.users.removeAdmin")
            : t("admin.users.makeAdmin")}
        </Button>
      </Stack>
    </WindowSection>
  );
}

function DisableSection({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const setDisabled = useSetDisabled(user.id);
  return (
    <WindowSection
      level={3}
      title={
        user.disabledAt ? t("admin.users.disabled") : t("admin.users.disable")
      }
      help={
        user.disabledAt
          ? t("admin.users.disabledNote")
          : t("admin.users.disableHelp")
      }
    >
      <Stack gap="sm" align="flex-start">
        <ErrorAlert error={setDisabled.error} />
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
      </Stack>
    </WindowSection>
  );
}

/** Deleted 7 days later; until then it can be cancelled (ACC-09). */
function DeleteSection({ user }: { user: AdminUser }) {
  const { t } = useTranslation();
  const format = useFormat();
  const setDeletion = useSetDeletion(user.id);
  return (
    <WindowSection
      level={3}
      title={t("admin.users.delete")}
      help={
        user.deletionDueAt
          ? t("admin.users.deletionNote", {
              date: format.date(user.deletionDueAt),
            })
          : t("admin.users.deleteHelp")
      }
    >
      <Stack gap="sm" align="flex-start">
        <ErrorAlert error={setDeletion.error} />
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
            color="red"
            onConfirm={() => setDeletion.mutateAsync(true)}
          />
        )}
      </Stack>
    </WindowSection>
  );
}

/**
 * One account: what it is, and what an admin can do with it (ACC-03, ACC-05, ACC-07, ACC-09). The own account is changed
 * in the settings.
 */
export function UserPage({ id }: { id: string }) {
  const { t } = useTranslation();
  const format = useFormat();
  const { data: user, error } = useQuery(adminUserQuery(id));
  const back = { to: "/admin", label: t("admin.users.back") };
  if (error instanceof ApiProblem && error.status === 404) {
    return <Page title={t("admin.users.notFound")} level={2} back={back} />;
  }
  if (user === undefined) {
    return error ? <LoadError error={error} /> : <Loading />;
  }
  return (
    <Page
      title={user.name ?? user.email}
      level={2}
      back={back}
      badges={<UserBadges user={user} />}
      description={[
        user.name === null ? t("admin.users.noName") : user.email,
        t("admin.users.since", { date: format.date(user.createdAt) }),
        t("admin.users.devices", { count: user.devices }),
        t("admin.users.fields", { count: user.fields }),
      ].join(", ")}
    >
      {user.isYou ? (
        <Text>{t("admin.users.own")}</Text>
      ) : (
        <div>
          {!user.disabledAt && <PasswordSection user={user} />}
          <AdminSection user={user} />
          <DisableSection user={user} />
          <DeleteSection user={user} />
        </div>
      )}
    </Page>
  );
}
