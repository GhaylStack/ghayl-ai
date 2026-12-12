// A full TenantThemeDto the GET /theme mock returns. Palette values are the
// framework light/dark defaults; typography + layout are inert here (the
// editor omits them) but must be present so the DTO round-trips.
export const THEME = {
  lightPalette: {
    primary: "#2563EB", secondary: "#0F172A", tertiary: "#6366F1",
    background: "#F8FAFC", surface: "#FFFFFF", error: "#DC2626",
    warning: "#F59E0B", success: "#16A34A", info: "#0284C7",
  },
  darkPalette: {
    primary: "#38BDF8", secondary: "#94A3B8", tertiary: "#818CF8",
    background: "#0B1220", surface: "#111827", error: "#F87171",
    warning: "#FBBF24", success: "#22C55E", info: "#38BDF8",
  },
  brandAssets: { logoUrl: null, logoDarkUrl: null, faviconUrl: null },
  typography: { fontFamily: "Inter", headingFontFamily: "Inter", fontSizeBase: 16, lineHeightBase: 1.5 },
  layout: { borderRadius: "0.5rem", defaultElevation: 1 },
  isDefault: true,
} as const;
