# ADR-0016: Change detection and combination

- Status: Accepted
- Date: 2026-11-15

## Context

Conflict detection compares the parts of a field with a tolerance of 1 cm ([ADR-0008](0008-field-versioning-conflicts-and-deletion.md), requirement CON-03). AgOpenGPS normalises every boundary when it is created and again after it is downloaded: it inserts points where they are far apart and removes points that are closer than about one metre to their neighbour (`FixFenceLine` in the AgOpenGPS source). The point list of a boundary can therefore change in a download and upload round trip even when the shape does not.

When the three-way comparison combines parts from different versions, the resulting state is not contained in the uploaded original alone, so it must be possible to rebuild it ([ADR-0015](0015-field-data-storage.md)).

Two devices can upload the same field at the same time.

## Decision

- **Shape comparison:** geometries are compared by shape, not point by point.
  - Coordinates are converted to metres in a local plane.
  - Two geometries are equal if their Hausdorff distance (the largest distance from any point of one geometry to the other) is at most 1 cm.
  - The comparison includes points between vertices (densification), so that inserted midpoints do not count as changes.
  - If both point lists already match point by point within 1 cm, the shape comparison is skipped.
- **Recorded combination:** when a version combines parts from the upload and from the current version, its version record states, for each part, which version it was taken from. A rebuild follows this record and does not repeat the comparison. Later changes to the comparison therefore never change existing history.
- **One transaction per write:** each write operation, from finding the field to recording the activity, runs in one database transaction. Simultaneous writes are processed one after another.

## Consequences

- Inserted points, a different starting point of a ring or a reversed direction do not count as changes.
- Fields from sources other than AgOpenGPS may receive one additional version after their first download into AgOpenGPS, because AgOpenGPS thins out dense boundaries. This is not a conflict, because the thinning gives the same result on every device.
- Very large boundaries (several thousand points) make the comparison noticeably slower, but it stays well within the clients' time limit.
- Version records of combined versions carry slightly more data.
- Write operations wait for each other. Because uploads are small, the waiting time is negligible.
