import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Page } from "../../components/Page.tsx";
import { Sheet } from "../../layout/Stage.tsx";
import { useDevicesContext } from "./devicesContext.ts";

/** The light page beside the list of devices. On phones it stands alone and leads back to the list. */
export function DeviceSheet({
  title,
  description,
  children,
}: {
  title: string;
  description?: string;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const { alone } = useDevicesContext();
  return (
    <Sheet label={alone ? undefined : title}>
      <Page
        title={title}
        description={description}
        level={alone ? 1 : 2}
        back={alone ? { to: "/devices", label: t("devices.back") } : undefined}
      >
        {children}
      </Page>
    </Sheet>
  );
}
