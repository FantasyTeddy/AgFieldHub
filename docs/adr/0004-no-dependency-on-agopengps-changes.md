# ADR-0004: No dependency on changes to AgOpenGPS

- Status: Accepted
- Date: 2026-11-14

## Context

The AgShare protocol in AgOpenGPS only transfers field boundaries and guidance lines (see [../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md)). A richer synchronisation protocol in AgOpenGPS would make complete field backups possible. However, AgOpenGPS is officially feature complete, and its successor, AgOpenWeb, is in development.

## Decision

AgFieldHub does not depend on new features in AgOpenGPS. It works with AgOpenGPS releases as they are.

## Considered options

- Propose a new synchronisation protocol for AgOpenGPS. Rejected: no new features are planned for AgOpenGPS.
- Use the existing AgShare client integration. Still under consideration.
- Provide a separate companion application that works with the AgOpenGPS field folders. Still under consideration.

## Consequences

- Anything beyond boundaries and guidance lines requires a component outside AgOpenGPS, such as a companion application.
- How AgFieldHub connects to AgOpenGPS is decided in a separate ADR.
