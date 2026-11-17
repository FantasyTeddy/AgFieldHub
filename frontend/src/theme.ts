import {
  createTheme,
  type CSSVariablesResolver,
  type MantineColorsTuple,
} from "@mantine/core";

// Shade 7 is the primary shade: white text on it has a contrast of about 5:1 (NFR-09).
const field: MantineColorsTuple = [
  "#eef7ee",
  "#dcefdc",
  "#b7dfb8",
  "#8fcd91",
  "#6cbd6f",
  "#55b359",
  "#3f9a43",
  "#2f7d32",
  "#256528",
  "#1b4d1e",
];

export const theme = createTheme({
  primaryColor: "field",
  primaryShade: 7,
  colors: { field },
  defaultRadius: "md",
  // System fonts only: no font files are loaded (NFR-13).
  fontFamily:
    "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif",
});

// Mantine's dimmed text (grey 6) has too little contrast on white; grey 7 has about 8:1 (NFR-09).
export const cssVariablesResolver: CSSVariablesResolver = (resolved) => ({
  variables: {},
  light: { "--mantine-color-dimmed": resolved.colors.gray[7] },
  dark: {},
});
