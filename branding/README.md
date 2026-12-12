# GhaylAI | غَيْل — Brand assets

Developer-ready logo assets for a general-purpose, bilingual open-source software starter kit.

## Asset map
| Path | Purpose |
|---|---|
| `logos/ghaylai-mark.svg` | Primary transparent G mark for Admin/Dashboard, login and sidebar; use one mark only. |
| `logos/ghaylai-mark.png` | Transparent raster fallback, 936×1024. |
| `logos/ghaylai-mark-monochrome-black.svg/.png` | One-color variant on light surfaces. |
| `logos/ghaylai-mark-monochrome-white.svg/.png` | One-color variant on dark surfaces. |
| `app-icons/app-icon-dark.svg` and `app-icon-dark-1024.png` | Dark application icon (also usable as a GitHub avatar). |
| `app-icons/app-icon-light.svg` and `app-icon-light-1024.png` | Light application icon. |
| `app-icons/ios-app-icon-1024.png` | Opaque 1024×1024 source icon; OS applies corner mask. |
| `app-icons/android-play-store-512.png` | 512×512 store-icon source. |
| `app-icons/android-adaptive-foreground.svg` and `android-adaptive-foreground-432.png` | Transparent Android adaptive foreground; 250px mark fits 264px safe zone. |
| `app-icons/android-adaptive-background-432.png` | Opaque background for the adaptive icon. |
| `favicon/favicon.svg`, `favicon.ico`, `favicon-16x16.png`, `favicon-32x32.png`, `favicon-48x48.png` | Browser icon variants. ICO includes 16/32/48/64/128/256 sizes. |
| `favicon/apple-touch-icon.png`, `icon-192.png`, `icon-512.png` | Touch/manifest icon source files. |
| `web/ghaylai-header-light.svg/.png` and `ghaylai-header-dark.svg/.png` | Bilingual header lockups for documentation/marketing, not a replacement for the existing application's text/layout. |

## Design notes
- The logo is a manually reconstructed SVG based on the supplied Gemini Nano Banana JPG. It has editable vector paths and gradients and does not embed the source raster. Fine details and gradients are approximations, not an exact extraction of a native design file.
- All colored/monochrome/icon variations use the same silhouette. Mobile icon backgrounds are intentionally square; do not bake in rounded masks. No unrelated placeholder name is included in the delivered production assets.
- Name: `GhaylAI` / `غَيْل`. Wordmark treatment: existing typography, dark (or light in dark mode) `Ghayl`, teal `Stack` with sufficient contrast. Header lockup text is outlined (Inter and Noto Sans Arabic were used for that optional standalone asset); the application's existing fonts are not changed. No font files are included.
- Retain the current design system, font metrics, theme colors, background and layout. This package does not introduce theme tokens or a redesign. Preserve tenant-specific branding and original upstream license/attribution.
- Store submission requires integration and platform testing later; these are source assets, not proof of app-store approval. Check the name and mark for potential trademark conflicts before public release.
