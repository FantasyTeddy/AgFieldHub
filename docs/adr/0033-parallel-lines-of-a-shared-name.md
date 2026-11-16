# ADR-0033: Parallel lines of a shared name

- Status: Accepted
- Date: 2026-11-16
- Amends: the change-only rule for guidance lines in [ADR-0032](0032-corrections-to-possible-bases.md)

## Context

AgOpenGPS names AB lines after their heading, so parallel lines can share a name. The `develop` client keeps one hash per line name. When a name has changed, it sends every line of that name, one after another, with endpoint 5 ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), section 12).

[ADR-0032](0032-corrections-to-possible-bases.md) replaces the line of a name that has a single line. A review found that this loses a line: when a device adds a parallel line under the name of an existing line, the client first sends the existing line, which changes nothing, and then the new one, which replaced the existing line. The existing line remained only in the history.

## Decision

- The server remembers, for each device and field, the name of the guidance line the device sent with its last request, and the lines of that name it sent in a row, for a few seconds (in memory, like the device's last request).
- If the same device then sends another line of that name, it is added, even if the name has a single line: the client sends every line of a changed name in a row, so the lines belong together. A line that matches one of that name (within the tolerance) is not added again.
- Such a line is added without a notice, unless the name has a line the row has not sent so far. The device may have changed or removed that line, which the client cannot send, so the addition gets a notice.
- The first line of such a row follows the rules of ADR-0032: it changes nothing if it matches a line of that name; a name with a single line has that line replaced; a name with several lines gets the line added, with a notice.
- The version records that the line was added, so that rebuilding its state does not depend on the order of requests.

## Consequences

- Adding a parallel line with the `develop` client keeps the existing line. If the first line of the row replaces a line another device changed, it is flagged by the rules of ADR-0032, and the following lines are added to it.
- The client sends lines only when it uploads a field, so two rows of the same name from one device are minutes apart.
- **Known limitation:** removing one of several lines of a name is not sent by the `develop` client; it sends the remaining lines, which change nothing. The line stays on the server until a complete upload. Changing one of them adds the new line with a notice, and the old line stays.
- After a restart of the server between two such requests, the second line replaces the first. The client sends them within the same second, so this is very unlikely, and the history keeps the replaced line.
- The simulation models several lines per name, so that these rules are checked.
