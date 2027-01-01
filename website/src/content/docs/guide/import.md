---
title: Importing fields
description: Creating fields from a shapefile, for example from an authority or a farm program.
---

Field boundaries that already exist as a shapefile do not need to be driven again. Authorities and many farm programs offer them for download.

AgFieldHub imports the boundaries and the names. Guidance lines and other values of the file are not imported.

## What the file needs

A shapefile consists of several files with the same name. AgFieldHub needs them together in one zip file:

| File | Contents |
|---|---|
| `.shp` | The boundaries |
| `.dbf` | The names and other values |
| `.prj` | The coordinate system |

Other files in the zip file, such as `.shx` and `.cpg`, can stay. If there is a `.cpg` file, keep it: it says how letters such as "ü" are stored.

The zip file can contain one shapefile and have up to 10 MB, 50 MB unpacked, and 500,000 boundary points. The number of fields is not limited.

## Importing

1. Choose "Fields", "Import", and then the zip file. Nothing is stored yet.
2. Under "Names", choose "Add column" and a column of the file. Several columns can be put together, with your own text in between. Without a column, the fields are numbered.
3. Check which fields are ticked. At first, all are, except fields whose boundary or name is already in AgFieldHub, boundaries that occur more than once in the file, and parts smaller than 50 m². Fields in the trash do not count as already there.
4. Choose "Import … fields" below the list.

To change a single name, click the field in the list or on the map and choose "Change name". Names cannot be changed after the import.

All devices of the farm can then download the fields.

### Files with many fields

Files from authorities often contain the fields of a whole region. "Filter" shows all fields with their values as a table. Filter a column there, for example the one with your farm number. Only fields that fit the filter are imported.

If you do not know which column to use, click one of your fields on the map and choose "Show values". The table then shows this field first.

The search only finds fields in the list. It does not change which ones are imported.

### Importing again

An import only creates new fields. It never changes existing ones, even if the boundary in the new file is different.

## Coordinate systems

AgFieldHub accepts files in WGS84 and in systems that differ from it by at most about 2 m, such as ETRS89, NAD83 and GDA2020. They can be in latitude and longitude, or in a common projection: UTM and other Transverse Mercator, Lambert conformal conic, Albers, or Web Mercator.

Other national systems are refused, for example the Swiss LV95 and the British National Grid. Save the file in WGS84 in the program it comes from, or convert it with a program such as [QGIS](https://qgis.org/).

With NAD83, ETRS89, GDA94 and NZGD2000, the page shows a note: the fields fit if the corrections of the tractor use the same system, as those of many RTK networks do. Otherwise, they are off by up to 2 m.

## After the import

- AgOpenGPS sets the points of a boundary anew and can cut off a corner slightly. When it uploads an imported field for the first time, this can create a new version. The imported boundary stays in the history.
- AgFieldHub keeps the whole file, with all its values, as long as one of its fields exists. It is part of the backups.
