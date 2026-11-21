import qrcode from "qrcode-generator";
import { useMemo } from "react";

/**
 * A QR code of a text, for example a link to open on a phone. Always dark on white, with the quiet zone that scanners
 * need, also in the dark colour scheme. Drawn as an SVG path, so no picture is loaded and nothing is inserted as HTML.
 */
export function QrCode({
  value,
  label,
  size = 144,
}: {
  value: string;
  label: string;
  size?: number;
}) {
  const { path, count } = useMemo(() => {
    const code = qrcode(0, "M");
    code.addData(value);
    code.make();
    const modules = code.getModuleCount();
    let d = "";
    for (let row = 0; row < modules; row++) {
      for (let column = 0; column < modules; column++) {
        if (code.isDark(row, column)) {
          d += `M${column + 4} ${row + 4}h1v1h-1z`;
        }
      }
    }
    return { path: d, count: modules + 8 };
  }, [value]);

  return (
    <svg
      // An inline SVG is named as one image with role="img"; an <img> element would need the picture as a file or data
      // URL.
      // oxlint-disable-next-line jsx-a11y/prefer-tag-over-role
      role="img"
      aria-label={label}
      width={size}
      height={size}
      viewBox={`0 0 ${count} ${count}`}
      shapeRendering="crispEdges"
      style={{ flex: "none", borderRadius: 4 }}
    >
      <rect width={count} height={count} fill="#ffffff" />
      <path d={path} fill="#000000" />
    </svg>
  );
}
