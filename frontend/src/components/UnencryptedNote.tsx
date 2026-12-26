import { Alert } from "@mantine/core";
import { IconInfoCircle, IconLockOpen2 } from "@tabler/icons-react";
import { useTranslation } from "react-i18next";
import { exposure } from "./connection.ts";
import classes from "./UnencryptedNote.module.css";

/**
 * Says that the connection is not encrypted (OPS-07; user's choice in M4): beside the server address, calmly in the own
 * network and as a warning over the internet; on the pages without login where a password is typed, only the warning. It describes a lasting state, so it is
 * not announced as an alert.
 */
export function UnencryptedNote({ place }: { place: "address" | "password" }) {
  const { t } = useTranslation();
  const exposed = exposure(window.location);
  if (exposed === "internet") {
    return (
      <Alert
        role="note"
        color="orange"
        variant="light"
        icon={<IconLockOpen2 aria-hidden />}
        title={place === "address" ? t("unencrypted.title") : undefined}
        classNames={{
          root: classes.warning,
          title: classes.warningTitle,
          icon: classes.warningIcon,
        }}
      >
        {place === "address"
          ? t("unencrypted.internet")
          : t("unencrypted.password")}
      </Alert>
    );
  }
  if (exposed === "network" && place === "address") {
    return (
      <Alert
        role="note"
        color="gray"
        variant="light"
        icon={<IconInfoCircle aria-hidden />}
        title={t("unencrypted.title")}
      >
        {t("unencrypted.network")}
      </Alert>
    );
  }
  return null;
}
