# ADR-0022: No contributor agreement

- Status: Accepted
- Date: 2026-11-15

## Context

[ADR-0009](0009-mit-licence.md) leaves open whether contributors must agree to a contributor agreement. GitHub's terms of service already license contributions to a repository under the repository's licence.

Options considered:

- No agreement beyond GitHub's terms.
- A Developer Certificate of Origin (DCO): each commit carries a `Signed-off-by` line, with which the contributor certifies that they have the right to submit it.
- A Contributor Licence Agreement (CLA), signed separately by each contributor.

## Decision

AgFieldHub uses no contributor agreement. Contributions are licensed under the MIT licence through GitHub's terms of service. Commits do not need a sign-off.

## Consequences

- Contributing involves no extra steps.
- There is no explicit statement by contributors about the origin of their code. Review remains the safeguard for the clean-room rule ([ADR-0002](0002-clean-room-implementation.md)).
- As stated in ADR-0009, changing the licence would require the agreement of all contributors.
