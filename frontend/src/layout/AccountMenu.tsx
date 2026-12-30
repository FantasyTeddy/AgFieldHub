import { ActionIcon, Menu } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import {
  IconBook2,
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
import { useFarmPlace } from "../api/farms.ts";
import { useLogout, useRequiredAccount } from "../api/session.ts";
import { useSiteTexts } from "../api/siteTexts.ts";
import { useErrorText } from "../components/useErrorText.ts";
import { FarmItems } from "./FarmMenu.tsx";
import classes from "./AccountMenu.module.css";

const project = "https://github.com/FantasyTeddy/AgFieldHub";

/** The guide on the website of the project, and the form for reporting a problem on GitHub. */
const helpLinks = [
  {
    label: "account.guide",
    href: "https://fantasyteddy.github.io/AgFieldHub/guide/",
    icon: IconBook2,
  },
  {
    label: "account.report",
    href: `${project}/issues/new?template=problem.yml`,
    icon: IconMessageReport,
  },
] as const;

/**
 * The logged-in user, with the way to the only farm, the settings, the legal pages (ACC-10), help and to log out, at the top
 * of every page.
 */
export function AccountMenu() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const { farms } = useFarmPlace();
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
        <ActionIcon
          variant="subtle"
          size="lg"
          className={classes.target}
          // The name is in the menu; the button only says it to screen readers.
          aria-label={`${t("account.menu")}: ${account.name}`}
          loading={logout.isPending}
        >
          <IconUserCircle size={24} aria-hidden />
        </ActionIcon>
      </Menu.Target>
      <Menu.Dropdown>
        <Menu.Label className={classes.who}>
          <span className={classes.name}>{account.name}</span>
          {account.email}
        </Menu.Label>
        {/* With several farms, these are in the menu of the farms (FRM-06). */}
        {farms.length === 1 && (
          <>
            <FarmItems farm={farms[0]} />
            <Menu.Divider />
          </>
        )}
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
