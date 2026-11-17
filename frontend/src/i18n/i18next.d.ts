import "i18next";
import type en from "./locales/en.json";

// Translation keys are checked against the English texts, the reference language (ADR-0034).
declare module "i18next" {
  interface CustomTypeOptions {
    defaultNS: "translation";
    resources: {
      translation: typeof en;
    };
  }
}
