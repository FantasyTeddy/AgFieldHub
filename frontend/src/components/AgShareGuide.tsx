import { Stack, Text, Title } from "@mantine/core";
import { useTranslation } from "react-i18next";
import classes from "./AgShareGuide.module.css";

const steps = ["download", "add", "upload", "repeat"] as const;

/** How to move from AgShare (UI-08), on a light page: the steps, in the order a farmer does them. */
export function AgShareGuide() {
  const { t } = useTranslation();
  return (
    <Stack gap="md" maw={640}>
      <Title order={2} fz="1.5rem">
        {t("agShare.title")}
      </Title>
      <Text>{t("agShare.intro")}</Text>
      <ol className={classes.steps}>
        {steps.map((step, index) => (
          <li key={step} className={classes.step}>
            <span className={classes.number} aria-hidden>
              {index + 1}
            </span>
            <div>
              <Text fw={700} size="lg">
                {t(`agShare.${step}.title`)}
              </Text>
              <Text c="dimmed">{t(`agShare.${step}.text`)}</Text>
            </div>
          </li>
        ))}
      </ol>
      <Text c="dimmed">{t("agShare.note")}</Text>
    </Stack>
  );
}
