# ADR-0032: Corrections to possible bases

- Status: Accepted
- Date: 2026-11-16
- Amends: [ADR-0031](0031-possible-bases-and-graded-flags.md)

## Context

An independent review of [ADR-0031](0031-possible-bases-and-graded-flags.md) and of the simulation of AgOpenGPS devices found situations that the rules or the simulation did not cover:

- A device without any possible base (for example a tablet that got the field folder copied by USB) uploads the field without a line that the current version has. The line stays without any flag, although the device may have deleted it.
- Parallel AB lines can have the same name, because AgOpenGPS names lines after their heading. The `develop` client keeps one hash per line name and sends each line of a shared name as its own change-only request ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), section 12). Each request replaced all lines of the name, so only the last one remained.
- If the client's read before a complete upload is lost, the previous read was left out instead, possibly a real download.
- If that read fails, the client sends the public flag as `false`, which made a public field private.
- After a rename, AgOpenGPS writes a download to a new folder and keeps the old folder with the same field id ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), section 6). An upload from the old folder silently reverted the name and the boundary.
- An upload to a field in the trash restores it ([ADR-0008](0008-field-versioning-conflicts-and-deletion.md), DEL-02), which was only visible in the activity log.
- Requests that are rejected (unreadable data, change-only requests for unknown fields or fields in the trash) leave no receipt, although ADR-0031 says every write request does.

## Decision

- **Without possible bases:** if a device without any possible base uploads a field without a part that the current version has, the part stays, and an attention entry is recorded.
- **Lines of a shared name:** a change-only request for a guidance line changes nothing if a line of that name has the same geometry. If the name has one line, the line is replaced. If the name has several lines and none matches, the line is added, and a notice is recorded. A line is never removed by a change-only request for another line.
- **The read before a complete upload** is a possible base like every other read. It is no longer left out.
- **Public flag:** the public flag of a complete upload is applied only if the upload directly follows the device's read of the field, or creates the field. Otherwise the stored flag is kept.
- **Earlier copies:** for each device and field, the server remembers the last state the device held under each name of the field, from its uploads and reads. If a complete upload has a name under which the device held the field before, that state is also a possible base.
- **Restore by upload:** restoring a field from the trash by an upload records a notice.
- **Receipts:** every accepted write request leaves a receipt. Rejected requests change nothing and leave none.

## Consequences

- A deletion on a device without a base, a line added to a shared name, an upload from an old folder and a restore by upload are flagged instead of silent.
- Keeping the read before a complete upload means more attention entries: the simulation measured about five times as many as when it is left out.
- **Known limitation:** a device whose only possible base is its read before the upload (for example a field folder copied by USB to a device that never uploaded or downloaded the field) appears to know the current version. Its upload is taken without a flag where it differs. The history keeps the replaced state. The simulation contains this situation as a test that must find it.
- A moved line of a shared name leaves its old geometry until the next complete upload of the device, together with a notice.
- AgOpenGPS cannot change the public flag, so keeping the stored flag loses no change a user made.
- Earlier copies add one state per device, field and name. Renames are rare.
