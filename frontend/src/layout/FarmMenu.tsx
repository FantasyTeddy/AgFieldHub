import { Menu } from "@mantine/core";
import {
  IconCheck,
  IconChevronDown,
  IconPlus,
  IconUsers,
} from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link, matchPath, useLocation } from "react-router";
import { attentionQuery } from "../api/attention.ts";
import {
  farmPath,
  useFarmName,
  useFarmPlace,
  type Farm,
} from "../api/farms.ts";
import { Logo } from "../components/Logo.tsx";
import { StatusBadge } from "../components/StatusBadge.tsx";
import { useFormat } from "../i18n/format.ts";
import classes from "./FarmMenu.module.css";

/** The window of the open farm, and creating another. */
function FarmItems({ farm }: { farm: Farm }) {
  const { t } = useTranslation();
  return (
    <>
      {/* Nothing in a farm that is to be deleted can be opened (FRM-08). */}
      {!farm.deletion && (
        <Menu.Item
          component={Link}
          to={farmPath(farm.id, "/manage")}
          leftSection={<IconUsers size={16} aria-hidden />}
        >
          {t(farm.role === "Owner" ? "farm.manage" : "farm.members.title")}
        </Menu.Item>
      )}
      <Menu.Item
        component={Link}
        to="/farms/new"
        leftSection={<IconPlus size={16} aria-hidden />}
      >
        {t("farm.new.title")}
      </Menu.Item>
    </>
  );
}

/**
 * The name of the open farm below the program's, at the same place with one farm and with several (FRM-06). Its menu changes to
 * another farm, to the same part of it, shows which farms have conflicts, and leads to the window of the open one.
 */
export function FarmMenu({ farm }: { farm: Farm }) {
  const { t } = useTranslation();
  const { farms } = useFarmPlace();
  const nameOf = useFarmName();
  const format = useFormat();
  const { pathname } = useLocation();
  const attention = useQuery(attentionQuery).data;
  const section = ["/fields", "/devices"].find((path) =>
    matchPath(`/farms/:farmId${path}/*`, pathname),
  );
  const conflictsOf = (id: string) =>
    attention?.farms.find(({ farmId }) => farmId === id)?.conflicts.length ?? 0;
  return (
    <span className={classes.brand}>
      <Logo size={28} className={classes.logo} />
      <Menu
        position="bottom-start"
        width="min(300px, calc(100vw - 32px))"
        // Like the menu of the account.
        withinPortal={false}
        withInitialFocusPlaceholder={false}
      >
        <Menu.Target>
          <button
            type="button"
            className={classes.target}
            aria-label={t("farm.open", { name: nameOf(farm.name) })}
          >
            <span className={classes.names}>
              <span className={classes.program} aria-hidden>
                {t("app.name")}
              </span>
              <span className={classes.name}>{nameOf(farm.name)}</span>
            </span>
            <IconChevronDown size={18} aria-hidden />
          </button>
        </Menu.Target>
        <Menu.Dropdown>
          <Menu.Label>{t("farm.menu")}</Menu.Label>
          <div className={classes.farms}>
            {farms.map((other) => {
              const conflicts = conflictsOf(other.id);
              return (
                <Menu.Item
                  key={other.id}
                  component={Link}
                  to={farmPath(other.id, section ?? "/")}
                  aria-current={other.id === farm.id ? "true" : undefined}
                  leftSection={
                    <span className={classes.tick}>
                      {other.id === farm.id && (
                        <IconCheck size={16} aria-hidden />
                      )}
                    </span>
                  }
                >
                  <span className={classes.farm}>
                    <span className={classes.farmName}>
                      {nameOf(other.name)}
                      {other.deletion && (
                        <span className={classes.deletion}>
                          {t("farm.deletion.menu", {
                            date: format.date(other.deletion.dueAt),
                          })}
                        </span>
                      )}
                    </span>{" "}
                    {conflicts > 0 && (
                      <StatusBadge status="conflict">
                        {t("farm.conflicts", { count: conflicts })}
                      </StatusBadge>
                    )}
                  </span>
                </Menu.Item>
              );
            })}
          </div>
          <Menu.Divider />
          <FarmItems farm={farm} />
        </Menu.Dropdown>
      </Menu>
    </span>
  );
}
