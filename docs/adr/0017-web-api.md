# ADR-0017: Web API

- Status: Accepted
- Date: 2026-11-15

## Context

The web interface ([ADR-0013](0013-technology-stack.md)) needs an API to the server. The AgShare compatibility API already uses paths under `/api/`, which are fixed by the clients. The web interface and the server are always shipped together ([ADR-0011](0011-single-self-contained-application.md)). A few pages need to show changes without being reloaded, such as the confirmation that a new device has connected.

Options considered: REST or GraphQL; a separate path prefix or a shared one; hand-written or generated client code; polling or a push connection (WebSockets, Server-Sent Events).

## Decision

- The web API uses REST with JSON.
- It is served under its own path prefix, `/app/api/`, separate from the AgShare compatibility API.
- The server publishes an OpenAPI description of the web API. The TypeScript types and request functions of the web interface are generated from it.
- Pages that need fresh data poll the server every few seconds. There is no push connection.

## Consequences

- The two APIs cannot collide, and each request clearly belongs to one of them.
- Inconsistencies between server and web interface are found when the web interface is built.
- The web API can change freely between releases.
- Changes appear in the web interface with a delay of a few seconds. Genuinely real-time features would require a push connection later.
