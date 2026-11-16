# ADR-0030: Recognising downloads

- Status: Superseded by [ADR-0031](0031-possible-bases-and-graded-flags.md)
- Date: 2026-11-15
- Supersedes: the rule in [ADR-0029](0029-device-base-from-uploads-only.md) that reads never change the device base

## Context

[ADR-0029](0029-device-base-from-uploads-only.md) sets the device base only by uploads, because a single read does not tell whether a device stored a field. A review found a second consequence: a device that downloads a field and then deliberately deletes or reverts another device's change sends an upload that looks like that of a device that is behind. The server keeps the other device's change, without a version or a conflict, and the deletion comes back with the next download.

Recordings of AgOpenGPS 6.8.6 and of the `develop` branch ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), sections 11 and 12) show how the download dialog reads fields:

- Opening the dialog requests the field list, then reads the first field as a preview.
- Selecting a field reads it for the preview.
- Opening a field reads it again, without requesting the field list. Preview and opening were 2 to 17 seconds apart.
- "Download All" requests the field list, then reads each field once.

Options considered:

- Recognise opening a field from the dialog as a download.
- Additionally turn the remaining doubtful cases (a read without a recognised download, followed by an upload) into conflicts.
- Keep ADR-0029 unchanged and document the limitation.

## Decision

- A read counts as a download if the same device read the same field before, at most 30 seconds earlier, and requested no field list in between. The device base then becomes the version it downloaded, and it knows all its parts.
- All other reads do not change the device base, as in ADR-0029: the automatic preview, reopening the dialog, "Download All" and the read before an upload.
- Recognised downloads are not recorded in the activity log.

## Consequences

- Downloading a field with "Open" and then deleting or reverting another device's change works as the user expects.
- After "Download All", a deletion or revert of another device's change is still ignored. A device that edits a part after "Download All" may also get an unnecessary conflict, as described in ADR-0029.
- Reopening the dialog always requests the field list first, so its automatic preview is never mistaken for a download.
- The rule depends on how the clients' download dialogs read fields. A client release that changes this needs new recordings ([ADR-0020](0020-test-strategy.md)).
- The server stores one unconfirmed read per device and field, and clears a device's unconfirmed reads when it requests the field list.
