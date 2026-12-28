import { Button, Modal, Title } from "@mantine/core";
import { useMediaQuery, useWindowEvent } from "@mantine/hooks";
import {
  Suspense,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  type ReactNode,
} from "react";
import { useTranslation } from "react-i18next";
import { useLocation } from "react-router";
import { ErrorBoundary } from "../components/ErrorBoundary.tsx";
import { Loading } from "../components/Loading.tsx";
import classes from "./AppWindow.module.css";

/**
 * A window over the page: a dialog with its name and a button to close it. On phones it fills the screen. Escape and a
 * click beside it close it too.
 */
export function AppWindow({
  title,
  onClose,
  children,
}: {
  title: string;
  onClose: () => void;
  children: ReactNode;
}) {
  const { t } = useTranslation();
  const heading = useRef<HTMLHeadingElement>(null);
  const dialog = useRef<HTMLDivElement>(null);
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  // Mantine would close it together with a dialog that asks something on top of it, so this window looks itself.
  useWindowEvent(
    "keydown",
    (event) => {
      if (event.key !== "Escape" || event.isComposing) {
        return;
      }
      const target = event.target instanceof Element ? event.target : null;
      const layer = target?.closest(
        '[aria-modal="true"], [data-mantine-escape-popover]',
      );
      const listOpen =
        target?.getAttribute("data-mantine-stop-propagation") === "true" ||
        target?.closest('[aria-haspopup][aria-expanded="true"]');
      if (!listOpen && (layer === dialog.current || target === document.body)) {
        onClose();
      }
    },
    { capture: true },
  );
  // A link inside the window replaces what had the focus; without this it would be lost (NFR-09).
  const { key } = useLocation();
  useEffect(() => {
    if (!dialog.current?.contains(document.activeElement)) {
      heading.current?.focus();
    }
  }, [key]);
  return (
    <Modal.Root
      opened
      onClose={onClose}
      closeOnEscape={false}
      returnFocus={false}
      fullScreen={phone}
      size="62rem"
      classNames={{ content: classes.window }}
      centered
    >
      <Modal.Overlay className={classes.overlay} />
      <Modal.Content ref={dialog}>
        <div className={classes.header}>
          <Modal.Title
            component="h1"
            ref={heading}
            tabIndex={-1}
            data-autofocus
            className={classes.title}
          >
            {title}
          </Modal.Title>
          <Button variant="default" onClick={onClose}>
            {t("app.close")}
          </Button>
        </div>
        {children}
      </Modal.Content>
    </Modal.Root>
  );
}

/** The content of a window. It scrolls below the heading, and starts at its top for each address. */
export function WindowBody({ children }: { children: ReactNode }) {
  const { pathname, search } = useLocation();
  const body = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    body.current?.scrollTo({ top: 0 });
  }, [pathname, search]);
  return (
    <div ref={body} className={classes.body}>
      <ErrorBoundary place={pathname + search}>
        <Suspense fallback={<Loading />}>{children}</Suspense>
      </ErrorBoundary>
    </div>
  );
}

/** One subject in a window: its name and what it is about at the left, the controls beside it; below it on phones. */
export function WindowSection({
  title,
  level = 2,
  help,
  children,
}: {
  title: string;
  /** 3 below the heading of an account. */
  level?: 2 | 3;
  help?: ReactNode;
  children: ReactNode;
}) {
  const titleId = useId();
  return (
    <fieldset aria-labelledby={titleId} className={classes.section}>
      <div className={classes.about}>
        <Title order={level} id={titleId} fz="md" lh={1.4}>
          {title}
        </Title>
        {help && <div className={classes.help}>{help}</div>}
      </div>
      <div className={classes.controls}>{children}</div>
    </fieldset>
  );
}
