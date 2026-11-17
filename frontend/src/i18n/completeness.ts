// Every text must exist in every language (LANG-02). A text missing in a translation fails the TypeScript build here;
// i18n.test.ts also finds texts that exist only in a translation, and empty texts.
import type de from "./locales/de.json";
import type en from "./locales/en.json";

/** The shape of the English texts, with any string as value. */
type Texts<T> = { [K in keyof T]: T[K] extends string ? string : Texts<T[K]> };

/** Fails to compile if a translation lacks a text of the English reference. */
type Complete<Translation extends Texts<typeof en>> = Translation;

export type Translations = [Complete<typeof de>];
