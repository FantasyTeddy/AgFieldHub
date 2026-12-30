import { Anchor, Box, Group, Text } from "@mantine/core";
import { IconArrowLeft } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useAccount } from "../api/session.ts";
import { siteTextQuery, textFor } from "../api/siteTexts.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { Loading } from "../components/Loading.tsx";
import { OperatorText } from "../components/OperatorText.tsx";
import { Page } from "../components/Page.tsx";
import { PublicPage } from "../layout/PublicPage.tsx";
import { Sheet } from "../layout/Stage.tsx";

/** The privacy policy or the legal notice (ACC-10): a page of the app when logged in, otherwise a page on its own,
 * also until the account has a name (FRM-07). */
export function LegalPage({ kind }: { kind: "PrivacyPolicy" | "LegalNotice" }) {
  const { t } = useTranslation();
  const account = useAccount();
  const title = t(kind === "PrivacyPolicy" ? "legal.privacy" : "legal.notice");
  if (account === null || account.name === null) {
    return <PublicLegalPage kind={kind} title={title} />;
  }
  return (
    <Sheet>
      <Page title={title}>
        <Box maw={760}>
          <LegalText kind={kind} />
        </Box>
      </Page>
    </Sheet>
  );
}

function LegalText({ kind }: { kind: "PrivacyPolicy" | "LegalNotice" }) {
  const { t, i18n } = useTranslation();
  const { data, error } = useQuery(siteTextQuery(kind));
  const text = textFor(data, i18n.language);
  return text ? (
    <OperatorText
      text={text.text}
      language={text.language}
      loading={<Loading />}
    />
  ) : data ? (
    <Text>{t("legal.empty")}</Text>
  ) : error ? (
    <ErrorAlert error={error} />
  ) : (
    <Loading />
  );
}

function PublicLegalPage({
  kind,
  title,
}: {
  kind: "PrivacyPolicy" | "LegalNotice";
  title: string;
}) {
  const { t } = useTranslation();

  return (
    <PublicPage title={title} reading>
      <Anchor
        component={Link}
        to="/"
        size="sm"
        style={{ alignSelf: "flex-start" }}
      >
        <Group gap={4} component="span">
          <IconArrowLeft size={16} aria-hidden />
          {t("legal.back")}
        </Group>
      </Anchor>
      <LegalText kind={kind} />
    </PublicPage>
  );
}
