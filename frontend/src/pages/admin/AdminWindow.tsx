import { Tabs } from "@mantine/core";
import { IconAlertTriangle } from "@tabler/icons-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useMatch, useNavigate } from "react-router";
import { useBackupProblem } from "../../api/admin.ts";
import { AppWindow, WindowBody } from "../../layout/AppWindow.tsx";
import classes from "./Admin.module.css";
import { BackupsTab } from "./BackupsTab.tsx";
import { operatorTexts } from "./operatorTexts.ts";
import { ServerTab } from "./ServerTab.tsx";
import { TextPage } from "./TextPage.tsx";
import { UserPage } from "./UserPage.tsx";
import { UsersTab } from "./UsersTab.tsx";
import { firstUsers } from "./usersView.ts";

/**
 * The administration (ACC-07), a window with tabs. What goes where follows a rule (architecture 6.2): a tab is for
 * something the admin comes back to, a setting is next to what it controls, and everything else about the server is on the
 * Server tab. An account and a text of the server have pages of their own below their tab. Admins see accounts and the
 * server, never other users' fields (ACC-03).
 */
export function AdminWindow({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const backupProblem = useBackupProblem();
  const navigate = useNavigate();
  // The tab is part of the address, so that the bell can lead to the backups.
  const { pathname, search } = useLocation();
  const asked = new URLSearchParams(search).get("tab");
  const user = useMatch("/admin/users/:id")?.params.id;
  const text = operatorTexts.find(({ path }) => path === pathname);
  const tab = text
    ? "server"
    : asked === "backups" || asked === "server"
      ? asked
      : "users";
  // Kept here, so that the list is as it was after a look at one of its accounts.
  const [users, setUsers] = useState(firstUsers);

  return (
    <AppWindow title={t("admin.title")} onClose={onClose}>
      <Tabs
        value={tab}
        onChange={(value) =>
          void navigate(
            value === null || value === "users"
              ? "/admin"
              : `/admin?tab=${value}`,
            // From an account or a text, the back button leads there again.
            { replace: !user && !text },
          )
        }
        keepMounted={false}
        className={classes.tabs}
      >
        <Tabs.List className={classes.tabList}>
          <Tabs.Tab value="users">{t("admin.tabs.users")}</Tabs.Tab>
          <Tabs.Tab value="server">{t("admin.tabs.server")}</Tabs.Tab>
          <Tabs.Tab
            value="backups"
            rightSection={
              backupProblem && (
                <>
                  <IconAlertTriangle
                    size={16}
                    aria-hidden
                    color="var(--mantine-color-yellow-filled)"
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
        </Tabs.List>
        <WindowBody>
          <Tabs.Panel value="users">
            {user ? (
              <UserPage id={user} />
            ) : (
              <UsersTab view={users} onView={setUsers} />
            )}
          </Tabs.Panel>
          <Tabs.Panel value="server">
            {text ? <TextPage key={text.kind} entry={text} /> : <ServerTab />}
          </Tabs.Panel>
          <Tabs.Panel value="backups">
            <BackupsTab />
          </Tabs.Panel>
        </WindowBody>
      </Tabs>
    </AppWindow>
  );
}
