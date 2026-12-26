import { Anchor, Group, Stack, Text, Title } from "@mantine/core";
import { IconArrowLeft } from "@tabler/icons-react";
import { Link } from "react-router";
import { useEffect, type ReactNode } from "react";
import { useTranslation } from "react-i18next";

/**
 * A page with its heading and, below it, an optional short description. The heading is also the title of the browser
 * tab.
 */
export function Page({
  title,
  description,
  back,
  badges,
  action,
  children,
}: {
  title: string;
  description?: ReactNode;
  /** A link back to the page above, shown above the title. */
  back?: { to: string; label: string };
  /** Badges next to the title, for example the status of a field. */
  badges?: ReactNode;
  /** The main action of the page, at the right of the heading; below it on narrow screens. */
  action?: ReactNode;
  children?: ReactNode;
}) {
  const { t } = useTranslation();
  const name = t("app.name");
  useEffect(() => {
    document.title = `${title} – ${name}`;
  }, [title, name]);

  return (
    <Stack gap="lg">
      <Group justify="space-between" align="flex-end" gap="md">
        <Stack gap={6}>
          {back && (
            <Anchor
              component={Link}
              to={back.to}
              size="sm"
              fw={600}
              style={{ alignSelf: "flex-start" }}
            >
              <Group gap={4} component="span">
                <IconArrowLeft size={16} aria-hidden />
                {back.label}
              </Group>
            </Anchor>
          )}
          <Group gap="sm" align="center">
            {/* Smaller on narrow phones, where a long German word would not fit. With a wide font it still does not: it
                breaks then, because a page wider than the screen is hard to use. */}
            <Title
              order={1}
              fz="clamp(1.25rem, 8vw, var(--mantine-h1-font-size))"
              style={{ overflowWrap: "anywhere" }}
            >
              {title}
            </Title>
            {badges}
          </Group>
          {description && <Text c="dimmed">{description}</Text>}
        </Stack>
        {action}
      </Group>
      {children}
    </Stack>
  );
}
