import { Anchor, Box, Group, Paper, Stack, Text, Title } from "@mantine/core";
import { IconArrowLeft, IconPlant2 } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useAccount } from "../api/session.ts";
import { siteTextQuery, textFor } from "../api/siteTexts.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { Loading } from "../components/Loading.tsx";
import { OperatorText } from "../components/OperatorText.tsx";
import { Page } from "../components/Page.tsx";
import { Panel } from "../components/Panel.tsx";
import { PublicFrame } from "../layout/PublicFrame.tsx";

/** The privacy policy or the legal notice (ACC-10): a page of the app when logged in, otherwise a panel on its own. */
export function LegalPage({ kind }: { kind: "PrivacyPolicy" | "LegalNotice" }) {
  const { t } = useTranslation();
  const account = useAccount();
  const title = t(kind === "PrivacyPolicy" ? "legal.privacy" : "legal.notice");
  if (account === null) {
    return <PublicLegalPage kind={kind} title={title} />;
  }
  return (
    <Page title={title}>
      <Panel>
        <Box p="md" maw={760}>
          <LegalText kind={kind} />
        </Box>
      </Panel>
    </Page>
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
  const name = t("app.name");

  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  return (
    <PublicFrame>
      <Paper
        withBorder
        shadow="sm"
        p="lg"
        w="100%"
        maw={760}
        style={{ alignSelf: "flex-start" }}
      >
        <Stack>
          <Group gap="xs">
            <IconPlant2
              size={28}
              aria-hidden
              color="var(--mantine-primary-color-filled)"
            />
            <Text component="span" fw={700} size="lg">
              {name}
            </Text>
          </Group>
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
          {/* Smaller on phones: "Datenschutzerklärung" is one word and would run out of the panel. */}
          <Title
            order={1}
            fz="clamp(1.25rem, 6vw, var(--mantine-h1-font-size))"
          >
            {title}
          </Title>
          <LegalText kind={kind} />
        </Stack>
      </Paper>
    </PublicFrame>
  );
}
