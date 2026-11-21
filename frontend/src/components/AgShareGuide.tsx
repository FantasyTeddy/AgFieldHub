import {
  Card,
  Group,
  List,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from "@mantine/core";
import { IconArrowsExchange, IconChevronDown } from "@tabler/icons-react";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import classes from "./AgShareGuide.module.css";

const steps = [
  "dashboard.welcome.agShareStep1",
  "dashboard.welcome.agShareStep2",
  "dashboard.welcome.agShareStep3",
  "dashboard.welcome.agShareStep4",
] as const;

/**
 * How to move from AgShare (UI-08): the steps, in the order a farmer does them. In columns, the steps stand side by side
 * where the width allows it.
 */
function AgShareGuide({ columns = false }: { columns?: boolean }) {
  const { t } = useTranslation();
  return (
    <Stack gap="xs">
      <Text size="sm">{t("dashboard.welcome.agShareIntro")}</Text>
      {columns ? (
        <ol className={classes.steps}>
          {steps.map((step, index) => (
            <li key={step} className={classes.step}>
              <span className={classes.number} aria-hidden>
                {index + 1}
              </span>
              <Text size="sm" component="span">
                {t(step)}
              </Text>
            </li>
          ))}
        </ol>
      ) : (
        <List type="ordered" spacing="xs" size="sm">
          {steps.map((step) => (
            <List.Item key={step}>{t(step)}</List.Item>
          ))}
        </List>
      )}
      <Text size="sm" c="dimmed">
        {t("dashboard.welcome.agShareNote")}
      </Text>
    </Stack>
  );
}

function GuideIcon() {
  return (
    <ThemeIcon
      variant="light"
      size={40}
      radius="sm"
      component="span"
      aria-hidden
    >
      <IconArrowsExchange size={22} />
    </ThemeIcon>
  );
}

/** The guide for moving from AgShare as a help card (UI-08), on the dashboard of an account without fields. */
export function AgShareCard() {
  const { t } = useTranslation();
  return (
    <Card withBorder padding="md">
      <Stack gap="sm">
        <Group gap="sm" wrap="nowrap">
          <GuideIcon />
          <Title order={2}>{t("dashboard.welcome.agShareTitle")}</Title>
        </Group>
        <AgShareGuide />
      </Stack>
    </Card>
  );
}

/**
 * The guide as a folded card across the page (UI-08), on the devices page: it is needed once, so it does not take the
 * room of the devices, but it stays reachable. Opened, the steps stand side by side.
 */
export function AgShareFold({
  open,
  onToggle,
}: {
  open: boolean;
  onToggle: () => void;
}) {
  const { t } = useTranslation();
  const bodyId = useId();
  return (
    <Card withBorder padding={0}>
      <h2 className={classes.heading}>
        <button
          type="button"
          className={classes.toggle}
          aria-expanded={open}
          aria-controls={open ? bodyId : undefined}
          onClick={onToggle}
        >
          <GuideIcon />
          <span className={classes.labels}>
            <span className={classes.title}>
              {t("dashboard.welcome.agShareTitle")}
            </span>
            <span className={classes.summary}>
              {t("devices.agShareSummary")}
            </span>
          </span>
          <IconChevronDown size={18} aria-hidden className={classes.chevron} />
        </button>
      </h2>
      {open && (
        <div id={bodyId} className={classes.body}>
          <AgShareGuide columns />
        </div>
      )}
    </Card>
  );
}
