# ADR-0024: oxlint instead of ESLint

- Status: Accepted
- Date: 2026-11-15
- Supersedes: the TypeScript linter in [ADR-0021](0021-development-tooling.md)

## Context

[ADR-0021](0021-development-tooling.md) chose ESLint with typescript-eslint, react-hooks and jsx-a11y for the frontend. The current Vite template uses TypeScript 7, the compiler rewritten in Go. typescript-eslint supports TypeScript only up to version 6.0, because TypeScript 7 no longer provides the JavaScript API it builds on. eslint-plugin-jsx-a11y supports ESLint only up to version 9. The Vite template has switched from ESLint to oxlint.

Options considered:

- ESLint with TypeScript 6.0 and ESLint 9 pinned.
- oxlint instead of ESLint.
- ESLint with TypeScript 7, an unsupported combination.

## Decision

- The frontend is linted with oxlint instead of ESLint.
- The linter covers the same areas as before: React hooks, accessibility (jsx-a11y rules) and TypeScript.
- Prettier, TypeScript strict mode and the rest of ADR-0021 are unchanged.

## Consequences

- The frontend uses current versions of TypeScript and the linter.
- One tool replaces ESLint and its plugins.
- oxlint has fewer rules than the ESLint ecosystem. Missing rules cannot be added through ESLint plugins.
