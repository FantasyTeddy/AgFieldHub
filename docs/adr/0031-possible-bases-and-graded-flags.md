# ADR-0031: Possible bases and graded flags

- Status: Accepted, amended by [ADR-0032](0032-corrections-to-possible-bases.md)
- Date: 2026-11-16
- Supersedes: [ADR-0029](0029-device-base-from-uploads-only.md) and [ADR-0030](0030-recognising-downloads.md)

## Context

The three-way comparison of [ADR-0008](0008-field-versioning-conflicts-and-deletion.md) needs to know which state of a field a device worked from. AgOpenGPS sends no version information. Uploads say exactly what a device holds. Reads do not say whether the device stored the field: the client reads a field for previews, when a field is opened, for Download All and before every complete upload ([../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md), sections 11 and 12).

Every rule tried so far turned this uncertainty into a silent mistake in some situation: counting reads as downloads silently overwrote other devices' changes (ADR-0008, ADR-0030), and ignoring reads silently ignored deliberate deletions after a download (ADR-0029).

A simulation of AgOpenGPS devices was built to check rules systematically. Simulated devices behave like release 6.8.6 and the `develop` branch. Random scenarios and seven example farms (from one tractor to a contractor at peak season) are checked after every upload against two rules: no change of another device is replaced without the uploading device knowing it or a flag, and no change a device sends is ignored without a flag.

## Decision

### Possible bases

- For each device and field, the server keeps what the device sent with its last upload, and every version the device read since.
- The read directly before a complete upload is left out: clients always read the field for its public flag before a complete upload, without storing it.
- These states are the device's possible bases. A device that has none is treated as having an empty field.

### Comparison of a complete upload

For each part, the value in the upload is compared with the current version and with the values of the part in the possible bases:

| Upload | Result | Without flag if | Otherwise |
|---|---|---|---|
| Equal to the current version | Unchanged | Always | – |
| Equal to a possible base (perhaps unchanged by the device) | The current value stays | All possible bases have this value | Attention entry |
| Equal to no possible base (changed by the device) | The upload's value becomes current | All possible bases have the current value | Notice, if a possible base has the current value; otherwise conflict |

### Change-only requests

A change-only request states its part explicitly. Its value becomes current. If not all possible bases have the current value, this is a notice if a possible base has the current value, and a conflict otherwise.

### Flags

- **Conflict:** the device changed the part without knowing the current value. As in ADR-0008: the upload becomes current, the field is marked as being in conflict, and both variants remain available.
- **Notice:** the device changed a part that another device had changed, and it may have known that change. The upload becomes current; the other variant remains in the history.
- **Attention entry:** the device may have changed the part back to an earlier value, or may simply not know the current value. The current value stays; the upload's value can be applied or dismissed.
- Notices and attention entries are shown once per upload. The dashboard shows a short summary of open ones; the field page shows the details.

### Receipts

Every received write request is kept as a receipt: the device, the time, the original or the recorded change ([ADR-0028](0028-change-requests-without-a-body.md)), and the resulting version, if any. This includes requests that change nothing.

## Consequences

- If every device uses its own API key, no device's change is silently replaced or ignored. Devices that share a key can silently overwrite each other's changes; the history keeps them.
- A device that is behind and has not read the field since its last upload is handled without any flag.
- Unnecessary flags remain, mainly attention entries after previews and notices after downloads. In the example farms, between 0 % (one tractor) and about 18 % (a contractor at peak season) of uploads get an attention entry, and up to about 8 % a notice.
- Leaving out the read before a complete upload only reduces unnecessary attention entries. It cannot cause a silent mistake.
- The rules do not rely on values being unique: a name typed again or a boundary imported again from the same file are handled.
- The rules do not depend on timing.
- The server stores, per device and field, the state of the last upload and the versions read since. Receipts add one record per write request.
- The simulation and the example farms are kept as tests. A change to the rules must keep them free of silent mistakes.
