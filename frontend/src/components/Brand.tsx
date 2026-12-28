import { Group, Text } from "@mantine/core";
import { useTranslation } from "react-i18next";
import { Logo } from "./Logo.tsx";
import classes from "./Brand.module.css";

/** The logo with the name beside it. */
export function Brand({ size = 28 }: { size?: number }) {
  const { t } = useTranslation();
  return (
    <Group gap="xs" wrap="nowrap" component="span">
      <Logo size={size} className={classes.logo} />
      <Text component="span" fw={700} size={size < 34 ? "lg" : "xl"}>
        {t("app.name")}
      </Text>
    </Group>
  );
}
