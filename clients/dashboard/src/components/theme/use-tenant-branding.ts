import { useLayoutEffect } from "react";
import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/auth/use-auth";
import { DEFAULT_DARK_PALETTE, DEFAULT_LIGHT_PALETTE, getTenantTheme, type PaletteDto } from "@/api/tenants";
import { useTheme } from "@/components/theme/theme-provider";
import { isPaletteColor, safeBrandAsset } from "@/lib/branding-assets";

export function useTenantTheme() {
  const { user, permissionsHydrated, impersonation } = useAuth();
  const queryKey = ["tenant", user?.tenant, "theme", user?.id, impersonation?.actorUserId] as const;
  const canView = !!user?.tenant && permissionsHydrated && user.permissions.includes("Permissions.Tenants.ViewTheme");
  const query = useQuery({
    queryKey,
    enabled: canView,
    queryFn: ({ signal }) => getTenantTheme(signal),
    refetchOnWindowFocus: "always",
  });
  return { query, queryKey, canView };
}

const tokens: Record<keyof PaletteDto, readonly string[]> = {
  primary: ["--primary", "--ring"],
  secondary: ["--secondary"],
  tertiary: ["--saffron", "--chart-2"],
  background: ["--background", "--surface-1"],
  surface: ["--card", "--popover", "--surface-2", "--surface-3"],
  error: ["--destructive"], warning: ["--warning"], success: ["--success"], info: ["--info"],
};

// A changed field overrides its semantic tokens. A logo-only row has no color overrides.
function paletteRules(palette: PaletteDto | undefined, defaults: PaletteDto): string {
  if (!palette) return "";
  const rules: string[] = [];
  for (const field of Object.keys(tokens) as (keyof PaletteDto)[]) {
    const color = palette[field];
    if (!isPaletteColor(color) || color.toUpperCase() === defaults[field]) continue;
    for (const token of tokens[field]) rules.push(token + ":" + color + " !important");
    if (field === "primary") {
      const stops = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950];
      const weights = [6, 12, 24, 45, 72, 100, 100, 86, 70, 55, 38];
      stops.forEach((stop, index) => {
        const shade = stop < 500 ? "white" : "black";
        rules.push("--brand-" + stop + ":color-mix(in srgb," + color + " " + weights[index] + "%," + shade + ") !important");
      });
    }
  }
  return rules.join(";");
}

export function useTenantBranding() {
  const { query, canView } = useTenantTheme();
  const { resolved } = useTheme();
  const theme = canView && !query.isError ? query.data : undefined;
  const assets = theme?.brandAssets;
  const light = paletteRules(theme?.lightPalette, DEFAULT_LIGHT_PALETTE);
  const dark = paletteRules(theme?.darkPalette, DEFAULT_DARK_PALETTE);
  const favicon = safeBrandAsset(assets?.faviconUrl);
  useLayoutEffect(() => {
    if (!light && !dark) return;
    const style = document.createElement("style");
    style.dataset.tenantPalette = "";
    style.textContent = ":root:not(.dark){" + light + "}:root.dark{" + dark + "}";
    document.head.append(style);
    return () => style.remove();
  }, [light, dark]);

  useLayoutEffect(() => {
    if (!favicon) return;
    const originals = Array.from(document.head.querySelectorAll<HTMLLinkElement>('link[rel="icon"]'));
    for (const link of originals) link.removeAttribute("rel");
    const icon = document.createElement("link");
    icon.rel = "icon";
    icon.href = favicon;
    document.head.append(icon);
    return () => {
      icon.remove();
      for (const link of originals) link.rel = "icon";
    };
  }, [favicon]);

  const logo = safeBrandAsset(assets?.logoUrl);
  return resolved === "dark" ? safeBrandAsset(assets?.logoDarkUrl) ?? logo : logo;
}
