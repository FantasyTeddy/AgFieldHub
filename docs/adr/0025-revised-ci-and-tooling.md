# ADR-0025: Revised CI and tooling

- Status: Accepted. The exception for documentation changes is superseded for pull requests by [ADR-0036](0036-ci-for-every-pull-request.md), the combinations of the end-to-end tests by [ADR-0040](0040-fewer-combinations-in-end-to-end-tests.md).
- Date: 2026-11-15
- Supersedes: the continuous integration section of [ADR-0021](0021-development-tooling.md)

## Context

[ADR-0021](0021-development-tooling.md) arranged CI to save GitHub Actions minutes while the repository is private: one Linux job on every change, and other platforms and browsers only weekly. A review of the project setup found further weaknesses: a failing step hid the results of all later checks, grouped Dependabot updates could be blocked by one breaking major update, the frontend and end-to-end tests duplicated their tooling, TypeScript linting used no type information, and C# style rules were not enforced beyond whitespace.

The expected number of CI minutes is well within the free allowance, so CI is set up as it would be for a public repository.

## Decision

### Continuous integration

- One workflow runs on every push to `main` and on every pull request, with parallel jobs:
  - **Backend:** restore, build and all .NET tests (including the architecture check) on Linux x64, Windows x64 and Linux ARM64. The format check runs on Linux x64.
  - **Frontend:** type check, linting, formatting check, tests and production build.
  - **Licences:** the licence check for NuGet packages ([ADR-0026](0026-licence-checks.md)).
  - **End-to-end:** one job per browser (Chromium, Firefox, WebKit), each running its desktop and phone projects in both languages. Browsers are cached.
- There is no separate weekly workflow.
- Changes that only touch documentation or Markdown files do not start the workflow. Superseded runs of pull requests are cancelled; every commit on `main` is checked.

### Dependency updates

- Dependabot proposes updates weekly. Minor and patch updates are grouped per ecosystem. Each major update gets its own pull request.
- New releases are proposed only after 7 days.
- Dependabot security updates are enabled.
- Known vulnerabilities in NuGet packages remain build errors in CI.

### Frontend tooling

- `frontend/` and `tests/e2e/` form one npm workspace with a single lock file. Prettier, oxlint and TypeScript are shared at the root.
- oxlint runs with type information, with at least the rules against unhandled and misused promises.

### C# code style

- A curated set of style rules is enforced as warnings: file-scoped namespaces, braces, placement of using directives, naming conventions and unnecessary using directives. Other style rules remain suggestions.

## Consequences

- CI reports all checks of a change at once and finishes sooner, but uses more minutes per change.
- Problems on Windows and ARM64 are found with the change that causes them.
- A breaking major update no longer holds back other updates.
- Freshly published, compromised package versions are less likely to be proposed.
- A newly published vulnerability blocks CI until the affected package is updated.
