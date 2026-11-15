# ADR-0010: English and German user interface

- Status: Accepted
- Date: 2026-11-15

## Context

[ADR-0001](0001-english-as-project-language.md) makes English the project language and the default user interface language, and leaves translation as a separate decision. Many AgOpenGPS users are not native English speakers. Adding translation support to an existing user interface is considerably more work than building it in from the start, and problems such as longer texts or language-specific formatting only show up once a second language exists.

## Decision

- The user interface is available in English and German from the first version.
- German means standard German, including "ß".
- Each user chooses their language in their account settings.
- Translations are maintained in the repository. No external translation platform is used for now.
- Guidance that users need (set-up instructions, explanations of restores and conflicts) is part of the user interface, so it is available in both languages.
- Operator documentation (installation, upgrades, backups) and project documentation remain in English.

## Consequences

- Every user-facing text must exist in both languages before a change is complete.
- Layouts must accommodate texts of different lengths.
- Dates, numbers and units must be formatted according to the user's settings.
- Further languages can be added later, possibly through a translation platform.
