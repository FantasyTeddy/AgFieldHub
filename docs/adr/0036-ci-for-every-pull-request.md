# ADR-0036: CI for every pull request

- Status: Accepted
- Date: 2026-12-26
- Supersedes: the exception for documentation changes in [ADR-0025](0025-revised-ci-and-tooling.md), for pull requests

## Context

[ADR-0025](0025-revised-ci-and-tooling.md) does not start CI for changes that only touch documentation or Markdown files. When the repository is public, the CI checks are required before a pull request can be merged into `main`. GitHub never reports the checks of a workflow that was skipped because of its path filter, so a pull request that only changes documentation would wait for them forever.

Options considered:

- Run CI for every pull request.
- Start the workflow, but skip its jobs for documentation changes. A skipped matrix job reports a single check without the names of its variants, so the required checks would still be missing.

## Decision

- CI runs for every pull request, whatever it changes.
- Pushes to `main` that only touch documentation or Markdown files still do not start CI.

## Consequences

- Every pull request can meet the required checks.
- Pull requests that only change documentation wait for the full CI run and use its minutes. Public repositories can use GitHub's standard runners free of charge.
