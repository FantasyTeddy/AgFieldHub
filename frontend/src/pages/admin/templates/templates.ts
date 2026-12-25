// The templates of the legal pages (ACC-10). The operator completes the parts in square brackets.
// The privacy policy describes what AgFieldHub stores: when that changes, both languages change with it (checked again at
// each release).
import noticeDe from "./notice.de.md?raw";
import noticeEn from "./notice.en.md?raw";
import privacyDe from "./privacy.de.md?raw";
import privacyEn from "./privacy.en.md?raw";

export const templates = {
  PrivacyPolicy: { en: privacyEn, de: privacyDe },
  LegalNotice: { en: noticeEn, de: noticeDe },
};
