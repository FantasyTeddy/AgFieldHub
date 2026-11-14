# ADR-0007: AgShare-compatible API as the first connector

- Status: Accepted
- Date: 2026-11-14

## Context

AgFieldHub must work with AgOpenGPS and AgOpenWeb without changes to either application ([ADR-0004](0004-no-dependency-on-agopengps-changes.md)). Both applications contain a client for the AgShare protocol with a configurable server address (see [../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md) and [../agopenweb/overview.md](../agopenweb/overview.md)).

The protocol only transfers field name, origin, boundaries and guidance lines. A companion application could transfer complete AgOpenGPS field folders, but it would require an installation on every machine. It would also only serve AgOpenGPS, which is being succeeded by AgOpenWeb. AgOpenWeb plans to transfer complete fields once a protocol for this exists.

Options considered:

- An AgShare-compatible API only.
- A companion application for AgOpenGPS field folders.
- Both.

## Decision

The first version of AgFieldHub connects to clients only through an AgShare-compatible API, implemented as a connector ([ADR-0006](0006-separate-protocols-and-formats-from-domain-model.md)). It supports the requests that AgOpenGPS and AgOpenWeb send today. Whether to support the public field search is decided separately.

No companion application is built for the first version.

A connector for transferring complete fields will be added once AgOpenWeb's protocol for this is available.

## Consequences

- Users only change the server address and API key in AgOpenGPS or AgOpenWeb. Nothing has to be installed on the machines.
- In the first version, field data is limited to what the protocol carries. Complete field backups are not possible yet.
- The server must behave as the clients expect, including their 5-second request time limit.
- Conflict detection is limited to what the server can infer from the requests it receives. The client sends no version information.
- The registration link in the client's settings dialog points to AgShare and cannot be changed by AgFieldHub.
- A companion application can still be added later as another connector if users need complete AgOpenGPS backups.
