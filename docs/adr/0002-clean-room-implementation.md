# ADR-0002: Clean-room implementation

- Status: Accepted
- Date: 2026-11-14

## Context

AgOpenGPS can upload and download fields to AgShare, a hosted service. The AgOpenGPS client is open source under the Apache-2.0 licence. The AgShare server is not public. AgFieldHub aims to be compatible with the AgOpenGPS client and must be freely licensable as open source.

## Decision

AgFieldHub is implemented independently. Its knowledge of the protocol and data formats comes only from:

- the public AgOpenGPS source code,
- public documentation,
- behaviour observed when running the public client.

Non-public source code, including the AgShare server, is not read, copied or paraphrased. This applies to contributors who have access to such code.

## Consequences

- Protocol documentation must cite its public sources (see [../agopengps/](../agopengps/)).
- Server behaviour that cannot be inferred from the client has to be designed independently. It may differ from AgShare.
- Contributions that appear to be based on non-public code will be declined.
