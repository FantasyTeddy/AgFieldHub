# Architecture Decision Records

This folder records significant project and architecture decisions. The format follows a simplified version of [MADR](https://adr.github.io/madr/).

Each record has a status:

- Proposed
- Accepted
- Rejected
- Deprecated
- Superseded by ADR-NNNN

A changed decision gets a new record that supersedes the old one. Accepted records are otherwise only corrected or completed in a detail, with the date of the amendment.

| ADR | Title | Status |
|---|---|---|
| [0001](0001-english-as-project-language.md) | English as project language | Accepted |
| [0002](0002-clean-room-implementation.md) | Clean-room implementation | Accepted |
| [0003](0003-self-hosting-first.md) | Self-hosting first | Accepted |
| [0004](0004-no-dependency-on-agopengps-changes.md) | No dependency on changes to AgOpenGPS | Accepted |
| [0005](0005-original-data-is-source-of-truth.md) | Original data is the source of truth | Accepted |
| [0006](0006-separate-protocols-and-formats-from-domain-model.md) | Protocols and formats are kept apart from the domain model | Accepted |
| [0007](0007-agshare-compatible-api-as-first-connector.md) | AgShare-compatible API as the first connector | Accepted |
| [0008](0008-field-versioning-conflicts-and-deletion.md) | Field versioning, conflict detection and deletion | Accepted, device base superseded by ADR-0031 |
| [0009](0009-mit-licence.md) | MIT licence | Accepted |
| [0010](0010-english-and-german-user-interface.md) | English and German user interface | Accepted |
| [0011](0011-single-self-contained-application.md) | Single self-contained application | Accepted, scripts superseded by ADR-0035 |
| [0012](0012-built-in-backups.md) | Built-in backups | Accepted |
| [0013](0013-technology-stack.md) | Technology stack | Accepted |
| [0014](0014-component-structure.md) | Component structure | Accepted, scripts superseded by ADR-0035 |
| [0015](0015-field-data-storage.md) | Field data storage | Accepted |
| [0016](0016-change-detection-and-combination.md) | Change detection and combination | Accepted |
| [0017](0017-web-api.md) | Web API | Accepted |
| [0018](0018-authentication-and-secrets.md) | Authentication and secrets | Accepted |
| [0019](0019-configuration-backups-and-logging.md) | Configuration, backup format, file cleanup and logging | Accepted |
| [0020](0020-test-strategy.md) | Test strategy | Accepted |
| [0021](0021-development-tooling.md) | Development tooling | Accepted, linter superseded by ADR-0024, CI by ADR-0025 |
| [0022](0022-no-contributor-agreement.md) | No contributor agreement | Accepted |
| [0023](0023-dependency-licence-policy.md) | Licence policy for dependencies | Accepted, checks superseded by ADR-0026 |
| [0024](0024-oxlint-instead-of-eslint.md) | oxlint instead of ESLint | Accepted |
| [0025](0025-revised-ci-and-tooling.md) | Revised CI and tooling | Accepted, documentation exception superseded for pull requests by ADR-0036, end-to-end combinations by ADR-0040 |
| [0026](0026-licence-checks.md) | Licence checks | Accepted |
| [0027](0027-management-commands-and-default-data-folder.md) | Management commands and default data folder | Accepted |
| [0028](0028-change-requests-without-a-body.md) | Change requests without a body | Accepted |
| [0029](0029-device-base-from-uploads-only.md) | Device base from uploads only | Superseded by ADR-0031 |
| [0030](0030-recognising-downloads.md) | Recognising downloads | Superseded by ADR-0031 |
| [0031](0031-possible-bases-and-graded-flags.md) | Possible bases and graded flags | Accepted, amended by ADR-0032 |
| [0032](0032-corrections-to-possible-bases.md) | Corrections to possible bases | Accepted, line rule amended by ADR-0033 |
| [0033](0033-parallel-lines-of-a-shared-name.md) | Parallel lines of a shared name | Accepted |
| [0034](0034-web-interface-libraries.md) | Web interface libraries | Accepted |
| [0035](0035-installers-and-https-with-docker.md) | Installers instead of scripts, and HTTPS with Docker | Accepted |
| [0036](0036-ci-for-every-pull-request.md) | CI for every pull request | Accepted |
| [0037](0037-website.md) | Website with the operator guide | Accepted |
| [0038](0038-farms.md) | Farms with members | Accepted |
| [0039](0039-import-of-fields.md) | Import of fields from files | Proposed |
| [0040](0040-fewer-combinations-in-end-to-end-tests.md) | Fewer combinations in end-to-end tests | Accepted |
