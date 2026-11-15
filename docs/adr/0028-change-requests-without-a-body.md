# ADR-0028: Change requests without a body

- Status: Accepted
- Date: 2026-11-15

## Context

[ADR-0005](0005-original-data-is-source-of-truth.md) states that every field version stores the data exactly as it was received. [ADR-0015](0015-field-data-storage.md) names restores and conflict resolutions as the only versions without an original.

The `develop` branch of AgOpenGPS deletes a guidance line with `DELETE /api/fields/{id}/ablines?name={name}` (see [../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md)). The request has no body. Its only data is the line name in the query string, a parameter like the field id in the path.

Options considered:

- Store the raw query string as the original, in its own format with a format reader.
- Store a JSON document that describes the request as the original.
- Store no original, and keep the parameters in the version record.

## Decision

- A change request without a body creates a version without an original.
- The version record stores the request's parameters, decoded: for a guidance line deletion, the name of the line.
- Rebuilding the state of such a version applies the recorded change to the previous state.
- Requests with a body are unaffected: their body is stored as the original ([ADR-0005](0005-original-data-is-source-of-truth.md)).

## Consequences

- The history states what was received, without presenting a parameter as a received document.
- Versions without an original are restores, conflict resolutions and change requests without a body.
- The exact encoding of the parameter in the request (for example `%20` or `+` for a space) is not kept. It carries no field data.
