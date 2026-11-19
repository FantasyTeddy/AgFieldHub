import {
  AppShell,
  Badge,
  Group,
  NavLink,
  Text,
  UnstyledButton,
  VisuallyHidden,
} from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import {
  IconLayoutDashboard,
  IconMap2,
  IconPlant2,
  IconSettings,
  IconTractor,
  type Icon,
} from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { Suspense } from "react";
import { useTranslation } from "react-i18next";
import { Link, Outlet, useMatch } from "react-router";
import { Loading } from "../components/Loading.tsx";
import { AccountMenu } from "./AccountMenu.tsx";
import { openConflictsQuery } from "../api/conflicts.ts";
import classes from "./AppLayout.module.css";

interface NavigationItem {
  path: string;
  label: "nav.dashboard" | "nav.fields" | "nav.devices" | "nav.settings";
  icon: Icon;
}

// The main navigation (UI-01).
const navigation: NavigationItem[] = [
  { path: "/", label: "nav.dashboard", icon: IconLayoutDashboard },
  { path: "/fields", label: "nav.fields", icon: IconMap2 },
  { path: "/devices", label: "nav.devices", icon: IconTractor },
  { path: "/settings", label: "nav.settings", icon: IconSettings },
];

/**
 * The number of open conflicts, shown at "Fields" on every page (UI-03). Asked again regularly, so that a new conflict
 * shows without reloading.
 */
function useOpenConflictCount(): number {
  return useQuery(openConflictsQuery).data?.length ?? 0;
}

/** The count of open conflicts at an item: shown as a badge, read out as words. */
function ConflictCount({
  item,
  className,
}: {
  item: NavigationItem;
  className?: string;
}) {
  const { t } = useTranslation();
  const count = useOpenConflictCount();
  if (item.path !== "/fields" || count === 0) {
    return null;
  }
  return (
    <>
      <Badge
        color="red.9"
        size="sm"
        circle={count < 10}
        className={className}
        aria-hidden
      >
        {count}
      </Badge>
      <VisuallyHidden>{t("nav.openConflicts", { count })}</VisuallyHidden>
    </>
  );
}

/** Whether the current page belongs to the navigation item. */
function useIsActive(path: string): boolean {
  return useMatch({ path, end: path === "/" }) !== null;
}

function SideItem({ item }: { item: NavigationItem }) {
  const { t } = useTranslation();
  const active = useIsActive(pattern(item));
  return (
    <NavLink
      component={Link}
      to={item.path}
      label={t(item.label)}
      leftSection={<item.icon size={20} aria-hidden />}
      rightSection={<ConflictCount item={item} />}
      active={active}
      aria-current={active ? "page" : undefined}
    />
  );
}

function BottomItem({ item }: { item: NavigationItem }) {
  const { t } = useTranslation();
  const active = useIsActive(pattern(item));
  return (
    <UnstyledButton
      component={Link}
      to={item.path}
      className={classes.bottomItem}
      data-active={active || undefined}
      aria-current={active ? "page" : undefined}
    >
      <item.icon size={24} aria-hidden />
      <Text size="xs" component="span" className={classes.bottomLabel}>
        {t(item.label)}
      </Text>
      {/* After the label, so that it is read after it; it is placed on the icon. */}
      <ConflictCount item={item} className={classes.bottomCount} />
    </UnstyledButton>
  );
}

/** Pages below a navigation item are part of it, for example /fields/123. */
function pattern(item: NavigationItem): string {
  return item.path === "/" ? "/" : `${item.path}/*`;
}

/** The frame of every page: header, navigation and content. On phones, the navigation is a bar at the bottom (UI-01). */
export function AppLayout() {
  const { t } = useTranslation();
  // Mantine's "sm" breakpoint. Read synchronously, so that the first render already has the right navigation.
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });

  return (
    <AppShell
      header={{ height: 56 }}
      navbar={{
        width: 220,
        breakpoint: "sm",
        collapsed: { mobile: true, desktop: phone },
      }}
      footer={{ height: 64, collapsed: !phone }}
      padding="md"
      classNames={{
        root: classes.shell,
        header: classes.header,
        navbar: classes.navbar,
      }}
    >
      <a href="#main" className={classes.skipLink}>
        {t("app.skipToContent")}
      </a>
      <AppShell.Header>
        <Group h="100%" px="md" justify="space-between" wrap="nowrap">
          <Group gap="xs" wrap="nowrap">
            <IconPlant2 size={28} aria-hidden className={classes.logo} />
            <Text component="span" fw={700} size="lg">
              {t("app.name")}
            </Text>
          </Group>
          <AccountMenu phone={phone} />
        </Group>
      </AppShell.Header>

      {!phone && (
        <AppShell.Navbar p="sm" component="nav" aria-label={t("nav.label")}>
          {navigation.map((item) => (
            <SideItem key={item.path} item={item} />
          ))}
        </AppShell.Navbar>
      )}

      <AppShell.Main id="main" tabIndex={-1} className={classes.main}>
        <Suspense fallback={<Loading />}>
          <Outlet />
        </Suspense>
      </AppShell.Main>

      {phone && (
        <AppShell.Footer component="nav" aria-label={t("nav.label")}>
          <Group h="100%" gap={0} grow wrap="nowrap">
            {navigation.map((item) => (
              <BottomItem key={item.path} item={item} />
            ))}
          </Group>
        </AppShell.Footer>
      )}
    </AppShell>
  );
}
