import { ActionIcon, Button, Menu } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import {
  IconBook2,
  IconChevronDown,
  IconExternalLink,
  IconFileText,
  IconLogout,
  IconMessageReport,
  IconSettings,
  IconShieldCog,
  IconUserCircle,
} from "@tabler/icons-react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useLogout, useRequiredAccount } from "../api/session.ts";
import { useSiteTexts } from "../api/siteTexts.ts";
import { useErrorText } from "../components/useErrorText.ts";
import classes from "./AccountMenu.module.css";

const project = "https://github.com/FantasyTeddy/AgFieldHub";

/** The guide and the form for reporting a problem, both on GitHub. */
const helpLinks = [
  {
    label: "account.guide",
    href: `${project}/blob/main/docs/guide/README.md`,
    icon: IconBook2,
  },
  {
    label: "account.report",
    href: `${project}/issues/new?template=problem.yml`,
    icon: IconMessageReport,
  },
] as const;

/** The logged-in user, with the way to the settings, the legal pages (ACC-10), help and to log out, at the top of
 * every page. */
export function AccountMenu({ phone }: { phone: boolean }) {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const errorText = useErrorText();
  const logout = useLogout();
  const texts = useSiteTexts();

  function logOut() {
    logout.mutate(undefined, {
      // The menu is closed by then, so a failure is shown as a notification on whatever page is open.
      onError: (error) =>
        notifications.show({ color: "red", message: errorText(error) }),
    });
  }

  return (
    <Menu
      position="bottom-end"
      width={240}
      // Inside the header, so that the menu is part of the page's landmarks, and without Mantine's focus placeholder,
      // which a menu may not contain: opening it with the keyboard focuses its first item (NFR-09 review).
      withinPortal={false}
      withInitialFocusPlaceholder={false}
    >
      <Menu.Target>
        {phone ? (
          <ActionIcon
            variant="subtle"
            size="lg"
            className={classes.target}
            aria-label={t("account.menu")}
            loading={logout.isPending}
          >
            <IconUserCircle size={24} aria-hidden />
          </ActionIcon>
        ) : (
          <Button
            variant="subtle"
            color="gray"
            className={classes.target}
            leftSection={<IconUserCircle size={20} aria-hidden />}
            rightSection={<IconChevronDown size={16} aria-hidden />}
            aria-label={`${t("account.menu")}: ${account.email}`}
            loading={logout.isPending}
            // A long address is cut off; the menu and the accessible name show it in full.
            maw={320}
            styles={{
              label: {
                display: "block",
                height: "auto",
                overflow: "hidden",
                textOverflow: "ellipsis",
              },
            }}
          >
            {account.email}
          </Button>
        )}
      </Menu.Target>
      <Menu.Dropdown>
        <Menu.Label>{account.email}</Menu.Label>
        <Menu.Item
          component={Link}
          to="/settings"
          leftSection={<IconSettings size={16} aria-hidden />}
        >
          {t("nav.settings")}
        </Menu.Item>
        {account.isAdmin && (
          <Menu.Item
            component={Link}
            to="/admin"
            leftSection={<IconShieldCog size={16} aria-hidden />}
          >
            {t("account.admin")}
          </Menu.Item>
        )}
        {(texts?.privacyPolicy || texts?.legalNotice) && <Menu.Divider />}
        {texts?.privacyPolicy && (
          <Menu.Item
            component={Link}
            to="/privacy"
            leftSection={<IconFileText size={16} aria-hidden />}
          >
            {t("legal.privacy")}
          </Menu.Item>
        )}
        {texts?.legalNotice && (
          <Menu.Item
            component={Link}
            to="/legal-notice"
            leftSection={<IconFileText size={16} aria-hidden />}
          >
            {t("legal.notice")}
          </Menu.Item>
        )}
        <Menu.Divider />
        {helpLinks.map((link) => (
          <Menu.Item
            key={link.label}
            component="a"
            href={link.href}
            target="_blank"
            // GitHub does not learn the address of this server.
            rel="noreferrer"
            leftSection={<link.icon size={16} aria-hidden />}
            rightSection={<IconExternalLink size={14} aria-hidden />}
          >
            {t(link.label)}
          </Menu.Item>
        ))}
        <Menu.Divider />
        <Menu.Item
          leftSection={<IconLogout size={16} aria-hidden />}
          onClick={logOut}
        >
          {t("account.logout")}
        </Menu.Item>
      </Menu.Dropdown>
    </Menu>
  );
}
