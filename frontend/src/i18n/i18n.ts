import i18next, { type BackendModule, type ResourceKey } from "i18next";
import { initReactI18next } from "react-i18next";

/** The languages of the web interface (ADR-0010). English is the reference and the fallback. */
export const languages = ["en", "de"] as const;
export type Language = (typeof languages)[number];

export function isLanguage(value: string): value is Language {
  return (languages as readonly string[]).includes(value);
}

/** The first of the browser's preferred languages that the web interface supports, used before login. */
export function browserLanguage(): Language {
  for (const preferred of navigator.languages) {
    const language = (preferred.split("-")[0] ?? "").toLowerCase();
    if (isLanguage(language)) {
      return language;
    }
  }
  return "en";
}

// Each language is loaded only when it is needed (ADR-0034).
const loadLocale: BackendModule = {
  type: "backend",
  init: () => {},
  read: (language, _namespace, callback) => {
    const loaders: Record<Language, () => Promise<{ default: ResourceKey }>> = {
      en: () => import("./locales/en.json"),
      de: () => import("./locales/de.json"),
    };
    if (!isLanguage(language)) {
      callback(new Error(`Unsupported language ${language}`), null);
      return;
    }
    loaders[language]().then(
      (module) => callback(null, module.default),
      (error: unknown) =>
        callback(
          error instanceof Error ? error : new Error(String(error)),
          null,
        ),
    );
  },
};

export const i18n = i18next.createInstance();

/** Starts translations in the given language. */
export async function initI18n(language: Language): Promise<void> {
  await i18n
    .use(loadLocale)
    .use(initReactI18next)
    .init({
      lng: language,
      fallbackLng: "en",
      supportedLngs: languages,
      ns: ["translation"],
      defaultNS: "translation",
      // React escapes values itself.
      interpolation: { escapeValue: false },
      react: { useSuspense: true },
    });
  document.documentElement.lang = language;
  i18n.on("languageChanged", (changed) => {
    document.documentElement.lang = changed;
  });
}
