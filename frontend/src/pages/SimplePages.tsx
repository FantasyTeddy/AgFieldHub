import { Anchor, Text } from "@mantine/core";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Page } from "../components/Page.tsx";

export function DashboardPage() {
  const { t } = useTranslation();
  return <Page title={t("dashboard.title")} />;
}

export function FieldsPage() {
  const { t } = useTranslation();
  return <Page title={t("fields.title")} />;
}

export function DevicesPage() {
  const { t } = useTranslation();
  return <Page title={t("devices.title")} />;
}

export function NotFoundPage() {
  const { t } = useTranslation();
  return (
    <Page title={t("notFound.title")}>
      <Text>{t("notFound.text")}</Text>
      <Anchor component={Link} to="/">
        {t("notFound.home")}
      </Anchor>
    </Page>
  );
}
