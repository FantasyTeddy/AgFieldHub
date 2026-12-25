/** The texts the operator writes (ACC-10), with their name in the translations and the page that edits them. */
export const operatorTexts = [
  { kind: "Welcome", name: "welcome", path: "/admin/texts/welcome" },
  { kind: "PrivacyPolicy", name: "privacy", path: "/admin/texts/privacy" },
  { kind: "LegalNotice", name: "notice", path: "/admin/texts/legal-notice" },
] as const;

export type OperatorTextEntry = (typeof operatorTexts)[number];
