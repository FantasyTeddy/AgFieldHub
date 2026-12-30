import { Title, type TitleProps } from "@mantine/core";
import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Page } from "../../components/Page.tsx";
import { Sheet } from "../../layout/Stage.tsx";
import { useDevicesContext } from "./devicesContext.ts";
import { useFarmPath } from "../../api/farms.ts";

/** The light page beside the list of devices. On phones it stands alone and leads back to the list. */
export function DeviceSheet({
  title,
  description,
  focus = false,
  children,
}: {
  title: string;
  description?: string;
  /** It replaces what the user acted on, so the title gets the focus. */
  focus?: boolean;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const { alone } = useDevicesContext();
  const inFarm = useFarmPath();
  return (
    <Sheet label={alone ? undefined : title}>
      <Page
        title={title}
        description={description}
        level={alone ? 1 : 2}
        focus={focus}
        back={
          alone
            ? { to: inFarm("/devices"), label: t("devices.back") }
            : undefined
        }
      >
        {children}
      </Page>
    </Sheet>
  );
}

/** The heading of a section, one level below the title, which is higher where the sheet is the page. */
export function SheetHeading(
  props: Omit<TitleProps, "order"> & { id?: string },
) {
  const { alone } = useDevicesContext();
  return <Title order={alone ? 2 : 3} size="h3" {...props} />;
}
