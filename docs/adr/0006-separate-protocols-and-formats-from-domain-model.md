# ADR-0006: Protocols and formats are kept apart from the domain model

- Status: Accepted
- Date: 2026-11-14

## Context

AgFieldHub serves several clients: AgOpenGPS and AgOpenWeb through the AgShare protocol, a web interface, and possibly other tools later. Each client uses its own protocol, and the field data arrives in several formats. Protocols and formats are defined outside this project and change independently of each other. If either leaks into the domain model, every external change spreads through the whole system.

## Decision

The system separates three roles:

- **Connectors** handle a protocol: transport, authentication, requests and responses. They pass received data on unchanged, and read only the values they need to route it, such as a field id.
- **Format readers and writers** translate between one data format and the domain model. A reader turns original data into the domain model. A writer produces a format from the domain model and documents what it cannot carry (see [ADR-0005](0005-original-data-is-source-of-truth.md)).
- **The domain model** describes fields, versions, users and organisations. It depends on no connector and no format.

Connectors and format readers and writers depend on the domain model. The domain model does not depend on them.

## Consequences

- A new client or protocol is supported by adding a connector.
- A new data format is supported by adding a reader and, if needed, a writer.
- Changes to an external protocol or format are contained in one component.
- The same format can be used by several connectors. For example, AgShare JSON is used by both AgOpenGPS and AgOpenWeb.
- The separation adds some structure that a single-client server would not need.
