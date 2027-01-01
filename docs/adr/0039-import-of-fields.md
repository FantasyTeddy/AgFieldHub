# ADR-0039: Import of fields from files

- Status: Proposed
- Date: 2026-12-31

## Context

Fields only arrive when a device uploads them. Authorities and farm programs hand out field boundaries as files, often many at once, and until now each boundary has to be driven again. The first format is the shapefile. GeoJSON, KML and ISOXML follow later.

A shapefile consists of several files with the same name: the shapes (`.shp`), a table with a row for each shape (`.dbf`) and the coordinate system (`.prj`). They are usually passed on in a zip file. The names of the columns differ by source, and no column is certain to hold a name.

The formats differ in how a file is read, but not in what happens afterwards: the user checks the fields, chooses which to import, and gets new fields.

## Decision

### One import for all formats

- A format reader turns a file into areas with their values, the columns of these values, and the rows that cannot be used. Everything after that is the same for every format: the page, the names, the comparison with existing fields and the storage.
- An import has two steps. The first reads the file and stores nothing. The second sends the file again, with the areas and names chosen. The server keeps nothing between the two.

### What is imported

- Boundaries and names. Other values of the file are not stored in the database, shown or exported; they stay in the original.
- Each separate part of a shape becomes a field of its own. AgOpenGPS takes every ring after the first for a hole. Parts may share an edge, but not cover the same ground.
- The user puts the names together from columns and text, and can change single ones. Names, filter and fields are on one page, without an order: a small file needs only the names, a large one is easier to name once it is filtered. The server stores the resulting name.
- An import only creates fields. It never changes an existing one. Areas whose boundary or name the farm already has are pointed out and not selected.
- Areas that repeat a boundary of the same file, and separate parts smaller than 50 m², are not selected either.
- A file can hold the fields of a whole region. The number of fields is therefore not limited, only the size of the file (10 MB, 50 MB unpacked) and the boundary points (500,000), because reading them takes memory. A filter by column chooses the own fields: only what fits it is imported. It shows the fields as a table, because the columns have no certain meaning and are only understood from the values of known fields. A search only finds fields in the list.
- Owners and members can import.

### Storage

- The file is the original ([ADR-0005](0005-original-data-is-source-of-truth.md)). All fields of an import refer to the same original, which is stored once.
- The first version of each field records the name of the file, the row, the part and the field's name. Together with the original, this rebuilds its state ([ADR-0015](0015-field-data-storage.md)).

### Shapefiles

- AgFieldHub reads the files itself, without a library. Only shapes and a simple table are needed, the format has not changed since the 1990s, and limits and faults can be handled where they occur.
- AgFieldHub converts the coordinates itself: latitude and longitude, Transverse Mercator (such as UTM), Lambert, Albers and Web Mercator. A general library would add thousands of coordinate systems and native code or large tables.
- Only coordinate systems are accepted whose positions differ from WGS84 by at most about 2 m. Older national systems, which would be off by up to 135 m without a further conversion, are refused.

## Consequences

- A new format needs a reader, and little else.
- The file is sent twice. Field boundaries of a farm are small, and nothing has to be cleaned up when the user leaves the page.
- The official file stays the better source for its other values, such as farm numbers. If they are needed later, they can be read from the originals.
- A file with many shapes of which one is imported is kept as a whole, as long as one of its fields exists.
- Positions in NAD83 differ from those of a receiver that uses WGS84 by more than 1 m. The server cannot know what the tractor uses, so the import page states it.
- AgOpenGPS re-spaces the points of a boundary and can lose a corner. Its first upload can therefore create a new version. The imported boundary stays in the history.
