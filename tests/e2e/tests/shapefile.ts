import { crc32 } from "node:zlib";

const metresPerDegree = 111_320;
const latitude = 47;
const metresPerDegreeLongitude =
  metresPerDegree * Math.cos((latitude * Math.PI) / 180);

/** A rectangle in metres east and north of the corner of the fields in agshare.ts. */
export interface Rectangle {
  east: number;
  north?: number;
  width: number;
  height: number;
  /** The upper corners are swapped, so that the boundary crosses itself. */
  crossed?: boolean;
}

export interface ShapefileRow {
  values: string[];
  parts: Rectangle[];
}

/** A zip archive whose files are stored without compression. */
function zip(files: [name: string, content: Buffer][]): Buffer {
  const local: Buffer[] = [];
  const central: Buffer[] = [];
  let offset = 0;
  for (const [name, content] of files) {
    const fileName = Buffer.from(name);
    const common = Buffer.alloc(26);
    common.writeUInt16LE(20, 0);
    common.writeUInt32LE(crc32(content), 10);
    common.writeUInt32LE(content.length, 14);
    common.writeUInt32LE(content.length, 18);
    common.writeUInt16LE(fileName.length, 22);
    const entry = Buffer.concat([
      Buffer.from("PK\x03\x04"),
      common,
      fileName,
      content,
    ]);
    const end = Buffer.alloc(14);
    end.writeUInt32LE(offset, 10);
    central.push(
      Buffer.concat([Buffer.from("PK\x01\x02\x14\x00"), common, end, fileName]),
    );
    local.push(entry);
    offset += entry.length;
  }
  const directory = Buffer.concat(central);
  const end = Buffer.alloc(22);
  end.write("PK\x05\x06", 0, "latin1");
  end.writeUInt16LE(files.length, 8);
  end.writeUInt16LE(files.length, 10);
  end.writeUInt32LE(directory.length, 12);
  end.writeUInt32LE(offset, 16);
  return Buffer.concat([...local, directory, end]);
}

function shape({ parts }: ShapefileRow): Buffer {
  const data = Buffer.alloc(44 + parts.length * 4 + parts.length * 5 * 16);
  data.writeInt32LE(5, 0);
  data.writeInt32LE(parts.length, 36);
  data.writeInt32LE(parts.length * 5, 40);
  let at = 44 + parts.length * 4;
  parts.forEach(({ east, north = 0, width, height, crossed }, index) => {
    data.writeInt32LE(index * 5, 44 + index * 4);
    const [left, right] = crossed ? [east + width, east] : [east, east + width];
    const corners = [
      [east, north],
      [left, north + height],
      [right, north + height],
      [east + width, north],
      [east, north],
    ] as const;
    for (const [x, y] of corners) {
      data.writeDoubleLE(8 + x / metresPerDegreeLongitude, at);
      data.writeDoubleLE(latitude + y / metresPerDegree, at + 8);
      at += 16;
    }
  });
  return data;
}

function shapes(rows: ShapefileRow[]): Buffer {
  const header = Buffer.alloc(100);
  const data = Buffer.concat([
    header,
    ...rows.flatMap((row, index) => {
      const content = shape(row);
      const start = Buffer.alloc(8);
      start.writeInt32BE(index + 1, 0);
      start.writeInt32BE(content.length / 2, 4);
      return [start, content];
    }),
  ]);
  data.writeInt32BE(9994, 0);
  data.writeInt32BE(data.length / 2, 24);
  data.writeInt32LE(1000, 28);
  data.writeInt32LE(5, 32);
  return data;
}

function table(columns: string[], rows: ShapefileRow[]): Buffer {
  const width = 30;
  const header = Buffer.alloc(32);
  header.set([3, 126, 1, 1]);
  header.writeInt32LE(rows.length, 4);
  header.writeInt16LE(32 + columns.length * 32 + 1, 8);
  header.writeInt16LE(1 + columns.length * width, 10);
  return Buffer.concat([
    header,
    ...columns.map((column) => {
      const field = Buffer.alloc(32);
      field.write(column);
      field.write("C", 11);
      field[16] = width;
      return field;
    }),
    Buffer.from("\r"),
    ...rows.map(({ values }) =>
      Buffer.from(
        ` ${columns.map((_, index) => (values[index] ?? "").padEnd(width)).join("")}`,
        "latin1",
      ),
    ),
    Buffer.from("\x1a"),
  ]);
}

/** A zipped shapefile with rectangles near the fields of agshare.ts. */
export function shapefile(
  columns: string[],
  rows: ShapefileRow[],
  datum: "WGS_1984" | "North_American_1983" = "WGS_1984",
): Buffer {
  const projection = `GEOGCS["GCS_${datum}",DATUM["D_${datum}",SPHEROID["GRS_1980",6378137.0,298.257222101]],PRIMEM["Greenwich",0.0],UNIT["Degree",0.0174532925199433]]`;
  return zip([
    ["fields.shp", shapes(rows)],
    ["fields.dbf", table(columns, rows)],
    ["fields.prj", Buffer.from(projection)],
  ]);
}
