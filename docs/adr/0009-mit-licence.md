# ADR-0009: MIT licence

- Status: Accepted
- Date: 2026-11-14

## Context

AgFieldHub is published as open source. The choice of licence determines what others may do with the code, in particular whether modified versions may be run as a hosted service without publishing the changes.

Related projects (AgOpenGPS, AgOpenWeb) use Apache-2.0. AgFieldHub does not plan to reuse their code.

Options considered:

- MIT.
- Apache-2.0.
- AGPL-3.0 for the server, with a permissive licence for protocol documents and client libraries.

## Decision

AgFieldHub is licensed under the MIT licence. The copyright holder is "AgFieldHub contributors".

## Consequences

- Anyone may use, modify and redistribute AgFieldHub, including running modified versions as a closed hosted service.
- The licence is short and widely understood, which lowers the barrier for users, companies and contributors.
- There is no explicit patent grant, unlike Apache-2.0.
- If code under another licence is ever included, its licence and notices must be kept with it.
- Changing the licence later would require the agreement of all contributors.
- A contributor agreement (such as a Developer Certificate of Origin) and a licence policy for third-party dependencies are decided separately.
