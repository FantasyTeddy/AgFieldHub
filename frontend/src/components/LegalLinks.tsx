import { Anchor, Group } from "@mantine/core";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useSiteTexts } from "../api/siteTexts.ts";

/** The links to the legal pages that are filled in, at the bottom of the pages without login (ACC-10). When logged in, they are
 * in the account menu. */
export function LegalLinks() {
  const { t } = useTranslation();
  const texts = useSiteTexts();
  if (!texts?.privacyPolicy && !texts?.legalNotice) {
    return null;
  }
  return (
    <Group
      component="nav"
      aria-label={t("legal.label")}
      justify="center"
      gap="lg"
      py="md"
    >
      {texts.privacyPolicy && (
        <Anchor component={Link} to="/privacy" size="sm">
          {t("legal.privacy")}
        </Anchor>
      )}
      {texts.legalNotice && (
        <Anchor component={Link} to="/legal-notice" size="sm">
          {t("legal.notice")}
        </Anchor>
      )}
    </Group>
  );
}
