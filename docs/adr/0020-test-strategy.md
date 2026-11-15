# ADR-0020: Test strategy

- Status: Accepted
- Date: 2026-11-15

## Context

The [requirements](../requirements.md) give each requirement an acceptance criterion. Compatibility with AgOpenGPS is critical, but AgOpenGPS is a Windows desktop application that cannot run in automated tests. The AgOpenGPS client code is public (Apache-2.0), but the project does not reuse AgOpenGPS code. Test frameworks are chosen during project setup ([ADR-0013](0013-technology-stack.md)).

## Decision

- **Test levels:**
  - **Unit tests** check core logic in isolation, for example the comparison rules, the 10-second rule and the shape comparison.
  - **Integration tests** check components with real dependencies, for example storage with a real SQLite database, format readers with real files, backup and restore, and upgrades from the previous release.
  - **API tests** start the whole server in memory and call it over HTTP. The AgShare API is tested with recorded request sequences from AgOpenGPS release 6.8.6 and the `develop` branch.
  - **End-to-end tests** run the main workflows of the web interface in a real browser, in both languages and at phone width.
  - **Manual tests** before each release follow a checklist with AgOpenGPS 6.8.6 on Windows (connect, upload, download, conflict, delete) and measure performance on a Raspberry Pi 4.
- **Recorded request sequences:** the requests that AgOpenGPS sends in typical situations are recorded and stored as test data. No AgOpenGPS code is used in tests.
- **Traceability:**
  - Every acceptance criterion is covered by at least one integration, API, end-to-end or manual test. These tests carry the id of the requirement they verify, and a report shows which requirements are covered.
  - Unit tests do not carry requirement ids. They may test the same rules in more detail, but they do not count towards requirement coverage.
  - There is no target percentage of covered code.

## Consequences

- Requirement coverage is measured on externally visible behaviour, so internal refactoring does not affect it.
- Recorded request sequences must be updated when a new AgOpenGPS release changes the client's behaviour.
- Details of the client's JSON handling (requirement API-10) are confirmed from recorded requests and the manual tests, not from AgOpenGPS code.
- Some aspects (the real client, performance on a Raspberry Pi) are only verified manually, once per release.
