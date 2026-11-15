# ADR-0029: Device base from uploads only

- Status: Accepted. The rule that reads never change the device base is superseded by [ADR-0030](0030-recognising-downloads.md).
- Date: 2026-11-15
- Supersedes: the first rule of the conflict detection in [ADR-0008](0008-field-versioning-conflicts-and-deletion.md) (the device base through a download)

## Context

[ADR-0008](0008-field-versioning-conflicts-and-deletion.md) records, for each device and field, the last version the device knew, through an upload or a download. A read immediately followed by a complete upload is not counted as a download (requirement CON-01: within 10 seconds).

Recordings of AgOpenGPS 6.8.6 and of the `develop` branch ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), sections 11 and 12) show that a read does not tell the server whether the device stored the field:

- Opening the download dialog reads the first field in the list automatically, as a preview.
- Selecting a field reads it for the preview. Opening it reads it again.
- "Download All" reads each field once.
- A read for the public flag can be followed by an upload that fails.

If such a read counts as a download, the device's next upload of its older copy looks like a change by that device, and silently replaces another device's change. Telling previews from downloads would rely on details of the client's dialogs.

Options considered:

- Count a read as a download only if the same device reads the same field again shortly after (preview, then open).
- Count only uploads.
- Keep the rule of ADR-0008.

## Decision

- The base of a device for a field is set only by its uploads: it is the version that resulted from the device's last upload, or the current version if that upload changed nothing. The per-part refinement in the architecture (section 3.2) still applies.
- Reads never change the base. The 10-second rule is no longer needed.
- Reads are not recorded as downloads in the activity log.

## Consequences

- No read, preview or failed upload can make a device look up to date.
- A device that downloads a field and then changes a part that another device had changed before the download causes a conflict, although it worked from the latest state. The latest upload is current anyway (CON-04), so the conflict asks the user to confirm, and no data is lost.
- A device that only downloads a field, and never uploaded it, has no base for it. Its first upload is compared as if its base were an empty field.
- Recognising real downloads (for example two reads of the same field within a short time) can be added later. It would only remove unnecessary conflicts.
- The activity log contains no downloads. Requirement CON-01 and the architecture are amended accordingly.
