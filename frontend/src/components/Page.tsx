import { Anchor, Group, Stack, Text, Title } from "@mantine/core";
import { IconArrowLeft } from "@tabler/icons-react";
import { use, useEffect, useRef, type ReactNode } from "react";
import { Link, NavigationType } from "react-router";
import { isFocusLost } from "../layout/focus.ts";
import { PageFrameContext, useTabTitle } from "../layout/windows.ts";
import classes from "./Page.module.css";

/**
 * A page with its heading and, below it, an optional short description.
 */
export function Page({
  title,
  tabTitle = title,
  level = 1,
  description,
  back,
  badges,
  action,
  footer,
  focus = false,
  children,
}: {
  title: string;
  /** The title of the browser tab, if the heading does not name the page; null when another part of the page sets it. */
  tabTitle?: string | null;
  /** 2 for the details beside a list, which has the heading of the page. */
  level?: 1 | 2;
  description?: ReactNode;
  /** A link back to the page above, shown above the title. */
  back?: { to: string; label: string };
  /** Badges next to the title, for example the status of a field. */
  badges?: ReactNode;
  /** The main action of the page, at the right of the heading; below it on narrow screens. */
  action?: ReactNode;
  /** At the lower edge of the side panel, always in view; below the content on phones. */
  footer?: ReactNode;
  /** It replaces what the user acted on, without a new address: the title gets the focus. */
  focus?: boolean;
  children?: ReactNode;
}) {
  useTabTitle(tabTitle);
  const heading = useRef<HTMLHeadingElement>(null);
  // After a link of the page before, which is gone. Going back leaves the user where they were.
  const { navigationType, behindWindow } = use(PageFrameContext);
  const followed = navigationType !== NavigationType.Pop && !behindWindow;
  useEffect(() => {
    if ((followed || focus) && isFocusLost()) {
      heading.current?.focus({ preventScroll: true });
    }
  }, [followed, focus]);

  return (
    <Stack gap="lg" className={footer ? classes.withFooter : undefined}>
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
              order={level}
              ref={heading}
              tabIndex={-1}
              className={classes.title}
              fz="clamp(1.375rem, 7vw, 1.6875rem)"
              lh={1.2}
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
      {footer && <div className={classes.footer}>{footer}</div>}
    </Stack>
  );
}
