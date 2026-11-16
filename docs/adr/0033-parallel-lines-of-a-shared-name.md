# ADR-0033: Parallel lines of a shared name

- Status: Accepted
- Date: 2026-11-16
- Amends: the change-only rule for guidance lines in [ADR-0032](0032-corrections-to-possible-bases.md)

## Context

AgOpenGPS names AB lines after their heading, so parallel lines can share a name. The `develop` client keeps one hash per line name. When a name has changed, it sends every line of that name, one after another, with endpoint 5 ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), section 12).

[ADR-0032](0032-corrections-to-possible-bases.md) replaces the line of a name that has a single line. A review found that this loses a line: when a device adds a parallel line under the name of an existing line, the client first sends the existing line, which changes nothing, and then the new one, which replaced the existing line. The existing line remained only in the history.

## Decision

- A change-only request for a guidance line that matches a line of the same name (within the tolerance) changes nothing. The server remembers this for the device and field, for a few seconds (in memory, like the device's last request).
- If the same device then sends another line of that name, it is added, even if the name has a single line. The client sends every line of a changed name in a row, so the first one confirmed an existing line.
- Otherwise the rules of ADR-0032 apply: a name with a single line has that line replaced; a name with several lines gets the line added, with a notice.
- The version records that the line was added, so that rebuilding its state does not depend on the order of requests.

## Consequences

- Adding a parallel line with the `develop` client keeps the existing line.
- After a restart of the server between two such requests, the second line replaces the first. The client sends them within the same second, so this is very unlikely, and the history keeps the replaced line.
- The simulation models several lines per name, so that these rules are checked.
