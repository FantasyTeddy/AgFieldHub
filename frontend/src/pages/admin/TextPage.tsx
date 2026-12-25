import {
  Badge,
  Button,
  Group,
  Menu,
  SegmentedControl,
  Stack,
  Tabs,
  Text,
  Textarea,
} from "@mantine/core";
import { IconChevronDown } from "@tabler/icons-react";
import { useQueryClient, useSuspenseQuery } from "@tanstack/react-query";
import { useRef, useState, type FormEvent } from "react";
import { flushSync } from "react-dom";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import {
  siteTextQuery,
  useSaveSiteText,
  type SiteTextKind,
  type TextChanges,
} from "../../api/siteTexts.ts";
import { useRequiredAccount } from "../../api/session.ts";
import { textDraftKey } from "../../api/textDrafts.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { OperatorText } from "../../components/OperatorText.tsx";
import { Page } from "../../components/Page.tsx";
import { Panel } from "../../components/Panel.tsx";
import { isLanguage, languages, type Language } from "../../i18n/i18n.ts";
import type { OperatorTextEntry } from "./operatorTexts.ts";
import type { templates as Templates } from "./templates/templates.ts";
import classes from "./TextPage.module.css";

/**
 * What was changed and not saved yet: only that, so that saving leaves the other languages as they are. It outlives the
 * page, so that a look at another page does not lose it; saving, cancelling and logging out end it.
 */
function useDraft(kind: SiteTextKind) {
  const queryClient = useQueryClient();
  const key = textDraftKey(useRequiredAccount().id, kind);
  const latestDraft = () => queryClient.getQueryData<TextChanges>(key);
  const [draft, setDraft] = useState(latestDraft);
  return {
    draft,
    change: (changes: TextChanges) => {
      const next = { ...latestDraft(), ...changes };
      queryClient.setQueryDefaults(key, { gcTime: Infinity });
      queryClient.setQueryData(key, next);
      setDraft(next);
    },
    latestDraft,
    discard: () => queryClient.removeQueries({ queryKey: key }),
  };
}

/**
 * Editing one of the operator's texts (ACC-10): a tab for each language it is written in, with the text and what visitors
 * see side by side, or one at a time on narrow screens.
 */
export function TextPage({ entry }: { entry: OperatorTextEntry }) {
  const { t } = useTranslation();
  const { kind, name } = entry;
  const { data: current } = useSuspenseQuery(siteTextQuery(kind));
  const main = isLanguage(current.serverLanguage)
    ? current.serverLanguage
    : "en";
  const navigate = useNavigate();
  const save = useSaveSiteText(kind);
  const { draft, latestDraft, change, discard } = useDraft(kind);
  const texts: TextChanges = { ...current.texts, ...draft };
  // The main language is always there, even while its text is not written.
  const shown = languages.filter(
    (language) => language === main || typeof texts[language] === "string",
  );
  const missing = languages.filter((language) => !shown.includes(language));
  const [selected, setSelected] = useState<Language>(main);
  const selectedNow = useRef<Language>(main);
  function select(next: Language) {
    selectedNow.current = next;
    setSelected(next);
  }
  const language = shown.includes(selected) ? selected : main;
  const text = texts[language] ?? "";
  const [view, setView] = useState("write");
  const [templateError, setTemplateError] = useState<unknown>(null);
  const field = useRef<HTMLTextAreaElement>(null);
  const list = `/admin?tab=server#text-${name}`;

  /** Changes texts and shows a language, with the focus in its text (NFR-09): the pressed button is gone afterwards. */
  function changeAndShow(changes: TextChanges, shownNext: Language) {
    flushSync(() => {
      change(changes);
      select(shownNext);
      setView("write");
    });
    field.current?.focus();
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(draft ?? {}, {
      onSuccess: () => void navigate(list),
    });
  }

  /** Loaded only when it is asked for: the templates are long. */
  async function insertTemplate(of: keyof typeof Templates) {
    setTemplateError(null);
    try {
      const { templates } = await import("./templates/templates.ts");
      // While it was loading, something may have been typed, the language removed, or the page closed.
      const latest: TextChanges = { ...current.texts, ...latestDraft() };
      const there = language === main || typeof latest[language] === "string";
      if (!field.current || !there || (latest[language] ?? "").trim() !== "") {
        return;
      }
      const filled = { [language]: templates[of][language] };
      // Whoever went on to another language keeps typing there.
      if (selectedNow.current === language) {
        changeAndShow(filled, language);
      } else {
        change(filled);
      }
    } catch (error) {
      setTemplateError(error);
    }
  }

  return (
    <Page
      title={t(`admin.texts.${name}.title`)}
      description={t(`admin.texts.${name}.help`)}
      back={{ to: list, label: t("admin.texts.back") }}
    >
      <Panel>
        <form onSubmit={submit} noValidate>
          <Stack p="md" gap="md">
            <ErrorAlert error={save.error ?? templateError} />
            <Tabs
              value={language}
              onChange={(value) => value && isLanguage(value) && select(value)}
              keepMounted={false}
            >
              <Group gap="xs" mb="md">
                <Tabs.List aria-label={t("admin.texts.languages")}>
                  {shown.map((each) => (
                    <Tabs.Tab
                      key={each}
                      value={each}
                      rightSection={
                        each === main && (
                          <Badge variant="light" size="sm">
                            {t("admin.texts.main")}
                          </Badge>
                        )
                      }
                    >
                      {t(`languages.${each}`)}
                    </Tabs.Tab>
                  ))}
                </Tabs.List>
                {missing.length > 0 && (
                  <Menu position="bottom-start" returnFocus={false}>
                    <Menu.Target>
                      <Button
                        variant="subtle"
                        disabled={save.isPending}
                        rightSection={<IconChevronDown size={16} aria-hidden />}
                      >
                        {t("admin.texts.addLanguage")}
                      </Button>
                    </Menu.Target>
                    <Menu.Dropdown>
                      {missing.map((each) => (
                        <Menu.Item
                          key={each}
                          onClick={() => changeAndShow({ [each]: "" }, each)}
                        >
                          {t(`languages.${each}`)}
                        </Menu.Item>
                      ))}
                    </Menu.Dropdown>
                  </Menu>
                )}
              </Group>
              <Tabs.Panel value={language}>
                <Stack gap="md">
                  <SegmentedControl
                    hiddenFrom="sm"
                    aria-label={t("admin.texts.view")}
                    value={view}
                    onChange={setView}
                    data={[
                      { value: "write", label: t("admin.texts.write") },
                      { value: "preview", label: t("admin.texts.preview") },
                    ]}
                  />
                  <div className={classes.columns} data-view={view}>
                    <Stack gap="xs" className={classes.write}>
                      <Textarea
                        ref={field}
                        label={t("admin.texts.text")}
                        description={t("admin.texts.markdown")}
                        lang={language}
                        autosize
                        minRows={kind === "Welcome" ? 6 : 14}
                        maxRows={28}
                        // What is typed while it is being saved would be lost.
                        readOnly={save.isPending}
                        value={text}
                        onChange={(event) =>
                          change({ [language]: event.currentTarget.value })
                        }
                      />
                      {/* Offered only for an empty text, so that it never replaces what someone wrote. */}
                      {kind !== "Welcome" && text.trim() === "" && (
                        <>
                          <Text size="sm" c="dimmed">
                            {t(`admin.texts.templateHelp.${name}`)}
                          </Text>
                          <div>
                            <Button
                              variant="default"
                              size="xs"
                              disabled={save.isPending}
                              onClick={() => void insertTemplate(kind)}
                            >
                              {t(`admin.texts.template.${language}`)}
                            </Button>
                          </div>
                        </>
                      )}
                    </Stack>
                    <div className={classes.preview}>
                      <Text
                        fw={500}
                        size="sm"
                        mb={4}
                        aria-hidden
                        className={classes.previewLabel}
                      >
                        {t("admin.texts.preview")}
                      </Text>
                      {/* Focusable, so that the arrow keys scroll it in every browser. */}
                      <section
                        className={classes.paper}
                        // oxlint-disable-next-line jsx-a11y/no-noninteractive-tabindex
                        tabIndex={0}
                        aria-label={t("admin.texts.preview")}
                      >
                        {text.trim() === "" ? (
                          <Text size="sm" c="dimmed">
                            {t("admin.texts.emptyPreview")}
                          </Text>
                        ) : (
                          // A link in a new tab, so that the page stays open.
                          <OperatorText
                            text={text}
                            language={language}
                            newTab
                            loading={<Loading />}
                          />
                        )}
                      </section>
                    </div>
                  </div>
                </Stack>
              </Tabs.Panel>
            </Tabs>
            {draft !== undefined && (
              <Text size="sm" c="dimmed">
                {t("admin.texts.draft")}
              </Text>
            )}
            <Group gap="sm">
              <Button type="submit" loading={save.isPending}>
                {t("admin.texts.save")}
              </Button>
              <Button
                variant="default"
                disabled={save.isPending}
                onClick={() => {
                  discard();
                  void navigate(list);
                }}
              >
                {t("app.cancel")}
              </Button>
              {language !== main && (
                <Button
                  variant="subtle"
                  color="red"
                  disabled={save.isPending}
                  ml="auto"
                  onClick={() => changeAndShow({ [language]: null }, main)}
                >
                  {t("admin.texts.remove", {
                    language: t(`languages.${language}`),
                  })}
                </Button>
              )}
            </Group>
          </Stack>
        </form>
      </Panel>
    </Page>
  );
}
