# ADR-0040: Fewer combinations in end-to-end tests

- Status: Accepted
- Date: 2027-01-01
- Supersedes: the combinations of the end-to-end tests in [ADR-0025](0025-revised-ci-and-tooling.md)

## Context

Every end-to-end test ran in three browsers, each at desktop and phone width and in both languages: twelve times. These tests take most of the time of a CI run. Screen size and language rarely affect each other.

## Decision

- In each browser, the end-to-end tests run at desktop width in English and at phone width in German.
- CI still runs Chromium, Firefox and WebKit for every change.

## Consequences

- Every browser, screen size and language is still tested, in half the runs.
- A fault that only appears at desktop width in German or at phone width in English is not found by these tests, for example a long German text that does not fit on a desktop page.
