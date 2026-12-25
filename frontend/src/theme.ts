import {
  Badge,
  Button,
  Card,
  Chip,
  createTheme,
  Fieldset,
  Input,
  Menu,
  Paper,
  Radio,
  Switch,
  type CSSVariablesResolver,
  type MantineColorsTuple,
} from "@mantine/core";
import classes from "./theme.module.css";

// Shade 7 is the primary shade in both colour schemes: white text on it has a contrast of about 5:1 (NFR-09).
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

// The dark scheme in neutral greys, without a tint (design pass, M3). Mantine uses shade 0 for text, 7 for the panels and
// 4 for borders.
const dark: MantineColorsTuple = [
  "#ececec",
  "#c9c9c9",
  "#adadad",
  "#828282",
  "#3b3b3b",
  "#2e2e2e",
  "#262626",
  "#1f1f1f",
  "#181818",
  "#121212",
];

export const theme = createTheme({
  primaryColor: "field",
  primaryShade: { light: 7, dark: 7 },
  colors: { field, dark },
  // Panels have 8 px corners, controls 6 px (design pass, M3).
  radius: { xs: "4px", sm: "6px", md: "8px", lg: "12px", xl: "16px" },
  defaultRadius: "sm",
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
    Card: Card.extend({
      defaultProps: { radius: "md" },
      classNames: { root: classes.panel },
    }),
    // A group of settings is a panel with its name as a heading inside, like the other panels.
    Fieldset: Fieldset.extend({
      defaultProps: { radius: "md" },
      classNames: { root: classes.fieldset, legend: classes.legend },
    }),
    // A dialog's heading row is not a page banner: as an HTML header it counted as a second one (NFR-09 review).
    ModalHeader: { defaultProps: { component: "div" } },
    // Things to click or type into have an edge of at least 3:1 against their background (NFR-09 review). Dividers
    // stay light.
    Input: Input.extend({ classNames: { input: classes.inputControl } }),
    Radio: Radio.extend({ classNames: { radio: classes.radioControl } }),
    Button: Button.extend({ classNames: { root: classes.buttonControl } }),
    Chip: Chip.extend({ classNames: { label: classes.chipControl } }),
    Switch: Switch.extend({ classNames: { track: classes.switchTrack } }),
    Paper: Paper.extend({
      defaultProps: { radius: "md" },
      classNames: { root: classes.panel },
    }),
  },
  // Animations are left out for users who ask their device for reduced motion.
  respectReducedMotion: true,
  // System fonts only: no font files are loaded (NFR-13).
  fontFamily:
    "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif",
});

// Mantine's dimmed text has too little contrast (NFR-09): grey 6 on white and dark 2 on the dark background are both
// below 4.5:1. Grey 7 has about 8:1 on white, dark 1 about 10:1 on the dark panels.
// The ground is the background behind the panels; the panels keep Mantine's body colour.
// The header: white text on the brand green, a soft green for what is not selected and a light green for accents. All
// three have more than 4.5:1 on either green (NFR-09).
function brand(background: string): Record<string, string> {
  return {
    "--app-brand": background,
    "--app-on-brand-muted": "#e3efe4",
    "--app-on-brand-accent": "#a6dba8",
  };
}

export const cssVariablesResolver: CSSVariablesResolver = (resolved) => ({
  variables: {},
  light: {
    "--mantine-color-dimmed": resolved.colors.gray[7],
    "--app-ground": "#f3f5f4",
    // Grey 6 on white: about 3.3:1.
    "--app-control-border": resolved.colors.gray[6],
    ...brand(resolved.colors.field[9]),
    // A disabled button stays readable: grey 7 on grey 2 (about 6.9:1).
    "--mantine-color-disabled": resolved.colors.gray[2],
    "--mantine-color-disabled-color": resolved.colors.gray[7],
  },
  dark: {
    "--mantine-color-dimmed": resolved.colors.dark[1],
    "--app-ground": "#141414",
    // Dark 3 on the panels and inputs: about 4:1.
    "--app-control-border": resolved.colors.dark[3],
    ...brand("#1c3a24"),
    // Dark 2 on dark 5 (about 6:1); Mantine's own grey on grey was hardly readable (M3 polish list).
    "--mantine-color-disabled": resolved.colors.dark[5],
    "--mantine-color-disabled-color": resolved.colors.dark[2],
  },
});
