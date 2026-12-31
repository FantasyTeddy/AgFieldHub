import {
  Badge,
  Button,
  Checkbox,
  Chip,
  createTheme,
  defaultVariantColorsResolver,
  Input,
  Menu,
  Paper,
  Radio,
  SegmentedControl,
  Switch,
  type CSSVariablesResolver,
  type MantineColorsTuple,
  type VariantColorsResolver,
} from "@mantine/core";
import classes from "./theme.module.css";

// The green of the app, from pale to the dark green of the side panel. Buttons and links take their colours from the
// variables below, not from one shade: what is readable differs between the panel, the light pages and the dark scheme.
const field: MantineColorsTuple = [
  "#eef5f2",
  "#dcebe5",
  "#cbe6d3",
  "#8fcf9b",
  "#5fb08a",
  "#3b8a78",
  "#2f7a6b",
  "#2a6a5e",
  "#1b5148",
  "#0d3832",
];

// Only for what needs the user.
const yellow: MantineColorsTuple = [
  "#fffbe6",
  "#fff3c4",
  "#ffe487",
  "#ffda57",
  "#ffd02e",
  "#f0b400",
  "#c99400",
  "#8f6a00",
  "#6b4e00",
  "#4a3600",
];

// Only for deleting, revoking and errors. White text on shade 7 has more than 7:1.
const red: MantineColorsTuple = [
  "#fdf0ee",
  "#fbe3df",
  "#f5c0b8",
  "#ffb0a3",
  "#ff9a8a",
  "#d9503c",
  "#c2331c",
  "#a82413",
  "#8d1c0d",
  "#7d1606",
];

// The dark scheme and the side panel. Mantine uses shade 0 for text, 7 for the surface and 4 for borders.
const dark: MantineColorsTuple = [
  "#eef5f3",
  "#a9bebb",
  "#8ea6a2",
  "#6f8986",
  "#27403d",
  "#243f3b",
  "#182f2c",
  "#122624",
  "#0c1917",
  "#0b1412",
];

// The surfaces of messages, badges and round icons: red for errors, yellow for what needs the user, green for all well,
// and quiet for the rest.
const surfaces: Partial<Record<string, [background: string, text: string]>> = {
  red: ["var(--app-error-surface)", "var(--app-on-error-surface)"],
  yellow: ["var(--app-notice-surface)", "var(--app-on-notice-surface)"],
  green: ["var(--app-selected)", "var(--app-on-selected)"],
  field: ["var(--app-selected)", "var(--app-on-selected)"],
  gray: ["var(--app-quiet)", "var(--mantine-color-text)"],
};

const variantColorResolver: VariantColorsResolver = (input) => {
  const resolved = defaultVariantColorsResolver(input);
  const color = input.color ?? input.theme.primaryColor;
  const primary = color === input.theme.primaryColor;
  const surface = surfaces[color];
  switch (input.variant) {
    case "filled":
      // The main button is white in the side panel, dark green on light pages and light in the dark scheme.
      return primary
        ? {
            ...resolved,
            background: "var(--app-main)",
            hover: "var(--app-main-hover)",
            color: "var(--app-on-main)",
          }
        : resolved;
    case "light":
      return surface
        ? {
            background: surface[0],
            hover: surface[0],
            color: surface[1],
            border: "1px solid transparent",
          }
        : resolved;
    case "subtle":
    case "transparent":
      return primary
        ? {
            ...resolved,
            // The hover colour of Mantine is the one for light pages, also in the side panel.
            hover:
              input.variant === "subtle" ? "var(--app-quiet)" : resolved.hover,
            color: "var(--mantine-color-anchor)",
          }
        : resolved;
    default:
      return resolved;
  }
};

export const theme = createTheme({
  primaryColor: "field",
  primaryShade: { light: 7, dark: 7 },
  colors: { field, yellow, red, dark },
  variantColorResolver,
  radius: { xs: "4px", sm: "8px", md: "10px", lg: "14px", xl: "20px" },
  defaultRadius: "sm",
  fontSizes: {
    xs: "0.8125rem",
    sm: "0.9375rem",
    md: "1.0625rem",
    lg: "1.1875rem",
    xl: "1.3125rem",
  },
  // Buttons and form controls show the hand pointer that people expect on web pages.
  cursorType: "pointer",
  headings: {
    fontWeight: "700",
    sizes: {
      h1: { fontSize: "1.875rem", lineHeight: "1.15" },
      h2: { fontSize: "1.1875rem", lineHeight: "1.3" },
      h3: { fontSize: "1rem", lineHeight: "1.4" },
    },
  },
  components: {
    // Badges in normal case, as the rest of the text (design pass, M3).
    Badge: Badge.extend({ styles: { label: { textTransform: "none" } } }),
    Menu: Menu.extend({ classNames: { item: classes.menuItem } }),
    // A dialog's heading row is not a page banner: as an HTML header it counted as a second one (NFR-09 review).
    ModalHeader: { defaultProps: { component: "div" } },
    // Things to click or type into have an edge of at least 3:1 against their background (NFR-09 review). Dividers
    // stay light.
    Input: Input.extend({ classNames: { input: classes.inputControl } }),
    // Said by screen readers when it appears.
    InputError: Input.Error.extend({ defaultProps: { role: "alert" } }),
    Checkbox: Checkbox.extend({
      defaultProps: { radius: "xs" },
      classNames: { input: classes.checkboxControl },
    }),
    Radio: Radio.extend({ classNames: { radio: classes.radioControl } }),
    Button: Button.extend({
      // Named, because Mantine asks for the colours above only when a variant is given.
      defaultProps: { variant: "filled" },
      classNames: { root: classes.buttonControl },
    }),
    Chip: Chip.extend({ classNames: { label: classes.chipControl } }),
    // All choices have an edge, and the chosen one is green, like the page that is open in the navigation.
    SegmentedControl: SegmentedControl.extend({
      classNames: {
        root: classes.choices,
        control: classes.choice,
        label: classes.choiceLabel,
        indicator: classes.chosen,
      },
    }),
    Switch: Switch.extend({ classNames: { track: classes.switchTrack } }),
    Paper: Paper.extend({
      defaultProps: { radius: "md" },
      classNames: { root: classes.panel },
    }),
  },
  // Animations are left out for users who ask their device for reduced motion.
  respectReducedMotion: true,
  // Delivered with the app, never loaded from another server (NFR-13). The system fonts are for the moment until it is
  // there, and for characters it does not have.
  fontFamily:
    "'Atkinson Hyperlegible Next Variable', system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif",
});

// Every pair of text and background here has more than 4.5:1, and every edge of a control more than 3:1 (NFR-09).
// The side panel has its own values, the same in both schemes: surfaces.css.
export const cssVariablesResolver: CSSVariablesResolver = () => ({
  variables: {},
  light: {
    "--mantine-color-text": "#0d2f2b",
    "--mantine-color-dimmed": "#4b625f",
    "--mantine-color-placeholder": "#4b625f",
    "--mantine-color-anchor": "#17594c",
    "--mantine-color-error": "#a82413",
    "--mantine-color-default-border": "#d0dad7",
    "--mantine-color-default-hover": "#e6eeeb",
    "--mantine-color-field-filled": "#0d3832",
    "--app-ground": "#f2f5f4",
    "--app-brand-mark": "#0d3832",
    "--app-quiet": "#e6eeeb",
    "--mantine-color-green-filled": "#17784e",
    "--app-control-border": "#6d8380",
    "--app-main": "#0d3832",
    "--app-main-hover": "#1b5148",
    "--app-on-main": "#fff",
    "--app-selected": "#cbe6d3",
    "--app-on-selected": "#0d3832",
    "--app-connected": "#17784e",
    "--app-error-surface": "#fbe3df",
    "--app-on-error-surface": "#7d1606",
    "--app-notice-surface": "#fff3c4",
    "--app-notice-edge": "#8f6a00",
    "--app-notice-text": "#6b4e00",
    "--app-on-notice-surface": "#4a3600",
    "--mantine-color-disabled": "#dfe6e4",
    "--mantine-color-disabled-color": "#4b625f",
  },
  dark: {
    "--mantine-color-text": "#eef5f3",
    "--mantine-color-dimmed": "#a9bebb",
    "--mantine-color-placeholder": "#a9bebb",
    "--mantine-color-anchor": "#8fcf9b",
    "--mantine-color-error": "#ff9a8a",
    "--mantine-color-field-filled": "#3b8a78",
    "--mantine-color-red-outline": "#ff9a8a",
    "--app-ground": "#0c1917",
    "--app-brand-mark": "#8fcf9b",
    "--app-quiet": "#243f3b",
    "--mantine-color-green-filled": "#55cf97",
    "--app-control-border": "#6f8986",
    "--app-main": "#eef5f3",
    "--app-main-hover": "#d3e2dd",
    "--app-on-main": "#0d2f2b",
    "--app-selected": "#2c5f51",
    "--app-on-selected": "#fff",
    "--app-connected": "#55cf97",
    "--app-error-surface": "#4a1a12",
    "--app-on-error-surface": "#ffd9d2",
    "--app-notice-surface": "#3a3208",
    "--app-notice-edge": "#ffd02e",
    "--app-notice-text": "#ffe487",
    "--app-on-notice-surface": "#ffeeb0",
    "--mantine-color-disabled": "#243f3b",
    "--mantine-color-disabled-color": "#a9bebb",
  },
});
