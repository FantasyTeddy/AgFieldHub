# AgOpenGPS Field Folder Format

This document describes how AgOpenGPS stores fields on disk. It is based on the public AgOpenGPS source code (see [ADR-0002](../adr/0002-clean-room-implementation.md)). It is currently an inventory of files. The format of each file is not yet documented.

Source: [AgOpenGPS-Official/AgOpenGPS](https://github.com/AgOpenGPS-Official/AgOpenGPS), commit `6b609b1` (2026-11-14). Mainly these folders under `SourceCode/`:

- `GPS/IO/`
- `AgOpenGPS.Core/Streamers/Field/`
- `GPS/Forms/Field/FormFieldExisting.cs`

Statements are verified against this source unless marked as an assumption.

## Location

- The base directory is `%USERPROFILE%\Documents\AgOpenGPS` by default. If a `WorkingDirectory` is set in the registry, it is `<WorkingDirectory>\AgOpenGPS` instead.
- Each field is a folder under `<base>\Fields\`, named after the field.
- The folder name is the only built-in identifier of a field. `agshare.txt`, which holds a GUID, exists only after an AgShare upload or download.

## Files in a field folder

| File | Content | Transferred by AgShare |
|---|---|---|
| `Field.txt` | Field header, including the local coordinate origin | Origin only |
| `Boundary.txt` | Outer boundary and inner boundaries, with drive-through flag | Yes, without drive-through flag |
| `TrackLines.txt` | Guidance tracks of all types | AB lines and curves only |
| `ABLines.txt`, `CurveLines.txt` | Older guidance line formats. Assumption: legacy files. | No |
| `Headland.txt` | Headland boundary | No |
| `Headlines.txt` | Headland lines | No |
| `Sections.txt` | Coverage (worked area) | No |
| `Contour.txt` | Contour recording | No |
| `Flags.txt` | Flags | No |
| `Tram.txt` | Tram lines | No |
| `RecPath.txt` | Recorded path | No |
| `Elevation.txt` | Elevation log | No |
| `BackPic.txt`, `BackPic.png` | Background image and its placement | No |
| `Field.kml`, `Flag.kml` | KML files. Assumption: exports derived from other files. | No |
| `agshare.txt` | AgShare field id | Not applicable |
| `agshare_sync.txt` | Record of the last AgShare upload | Not applicable |

Files outside field folders, such as `environment.xml`, `AllSettings.csv`, `AllFields.kml` and log files, are application data rather than field data.

## Open questions

- The format of each file: structure, coordinate system (assumption: local easting and northing relative to the origin in `Field.txt`), number formatting.
- Which files are written continuously while driving and which only on explicit changes.
- How AgOpenGPS behaves when files change on disk while a field is open.
- What happens to a field's identity when its folder is renamed.
- Format differences between AgOpenGPS releases.
