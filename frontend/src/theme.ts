import {
  createTheme,
  Menu,
  NavLink,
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

export const theme = createTheme({
  primaryColor: "field",
  primaryShade: { light: 7, dark: 7 },
  colors: { field },
  defaultRadius: "md",
  // Buttons and form controls show the hand pointer that people expect on web pages.
  cursorType: "pointer",
  components: {
    NavLink: NavLink.extend({ classNames: { root: classes.navLink } }),
    Menu: Menu.extend({ classNames: { item: classes.menuItem } }),
  },
  // Animations are left out for users who ask their device for reduced motion.
  respectReducedMotion: true,
  // System fonts only: no font files are loaded (NFR-13).
  fontFamily:
    "system-ui, -apple-system, 'Segoe UI', Roboto, 'Helvetica Neue', Arial, sans-serif",
});

// Mantine's dimmed text has too little contrast (NFR-09): grey 6 on white and dark 2 on the dark background are both
// below 4.5:1. Grey 7 has about 8:1 on white, dark 1 about 7.7:1 on the dark background.
export const cssVariablesResolver: CSSVariablesResolver = (resolved) => ({
  variables: {},
  light: { "--mantine-color-dimmed": resolved.colors.gray[7] },
  dark: { "--mantine-color-dimmed": resolved.colors.dark[1] },
});
