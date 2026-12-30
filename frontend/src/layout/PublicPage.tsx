import { Stack, Title } from "@mantine/core";
import type { ReactNode } from "react";
import { Brand } from "../components/Brand.tsx";
import { LegalLinks } from "../components/LegalLinks.tsx";
import classes from "./PublicPage.module.css";
import { useTabTitle } from "./windows.ts";

/**
 * A page without login: the logo, the heading and the content in one column on the green, the legal links at its end
 * (ACC-10). A long text is on a light page instead, where it reads better.
 */
export function PublicPage({
  title,
  reading = false,
  children,
  end,
}: {
  title: string;
  reading?: boolean;
  children: ReactNode;
  /** After the content, set apart by a line. */
  end?: ReactNode;
}) {
  useTabTitle(title);
  return (
    <div
      className={`${classes.page} ${reading ? classes.reading : "deep"}`}
      data-mantine-color-scheme={reading ? undefined : "dark"}
    >
      <div className={classes.column}>
        <main>
          <div className={classes.brand}>
            <Brand size={44} />
          </div>
          <Stack align="stretch">
            {/* Smaller on phones: "Datenschutzerklärung" is one word and would run off the screen. */}
            <Title
              order={1}
              tabIndex={-1}
              className={classes.title}
              fz="clamp(1.375rem, 7vw, 1.6875rem)"
              lh={1.2}
            >
              {title}
            </Title>
            {children}
          </Stack>
          {end && <div className={classes.end}>{end}</div>}
        </main>
        <LegalLinks />
      </div>
    </div>
  );
}
