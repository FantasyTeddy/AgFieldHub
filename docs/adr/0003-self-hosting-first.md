# ADR-0003: Self-hosting first

- Status: Accepted
- Date: 2026-11-14

## Context

Users of AgOpenGPS currently have no way to run their own field data server. Farms, contractors and communities may want to keep their data on infrastructure they control.

## Decision

AgFieldHub is designed primarily for self-hosting. Whether a public hosted instance will be offered is not decided. If one is offered, it runs the same software as a self-hosted installation.

## Consequences

- Installation, upgrades and backups must be simple enough for non-specialists.
- The project must not require proprietary cloud services. Any external dependency must have a self-hostable option.
- Features that only make sense on a large hosted service have low priority.
