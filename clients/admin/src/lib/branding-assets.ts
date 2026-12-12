import { tokenStore } from "@/auth/token-store";
import type { TenantThemeDto } from "@/api/tenants";
import { env } from "@/env";

export type BrandUpload = { fileName: string; contentType: string; data: number[] };

export function safeBrandAsset(value?: string | null): string | undefined {
  if (!value || value.length > 2048 || value !== value.trim() || /[\\\s]/.test(value)) return;
  if (!value.startsWith("/") && !/^https?:\/\//i.test(value)) return;
  if (value.startsWith("//")) return;
  try {
    const api = new URL(env.apiBase || "/", window.location.origin);
    const url = new URL(value, api.origin);
    const trusted = [window.location.origin, api.origin, ...env.brandingAssetOrigins];
    if (import.meta.env.DEV && ["localhost", "127.0.0.1"].includes(window.location.hostname)) {
      trusted.push("http://localhost:9000");
    }
    if (!trusted.includes(url.origin) || url.username || url.password) return;
    const loopback = ["localhost", "127.0.0.1", "[::1]"].includes(url.hostname);
    if (url.protocol !== "https:" && !(url.protocol === "http:" && (loopback || url.origin === window.location.origin))) return;
    return url.href;
  } catch {
    return;
  }
}

export const isPaletteColor = (value: unknown): value is string =>
  typeof value === "string" && /^#(?:[a-f\d]{6}|[a-f\d]{8})$/i.test(value);

export type AssetSlot = "logo" | "logoDark" | "favicon";
export type BrandFiles = Partial<Record<AssetSlot, File>>;

// Encode only the selected files, using the native FileUploadRequest contract.
export async function withBrandUploads(theme: TenantThemeDto, files: BrandFiles): Promise<TenantThemeDto> {
  const session = tokenStore.getAccessToken();
  const brandAssets = { ...theme.brandAssets };
  for (const slot of ["logo", "logoDark", "favicon"] as const) {
    const file = files[slot];
    if (!file) continue;
    const bytes = new Uint8Array(await file.arrayBuffer());
    brandAssets[slot] = { fileName: file.name, contentType: file.type, data: Array.from(bytes) };
  }
  if (!session || tokenStore.getAccessToken() !== session) throw new Error("Session changed");
  return { ...theme, brandAssets };
}


// The local provider returns a storage key. S3 returns its public URL.
export function normalizeBrandAssets(theme: TenantThemeDto): TenantThemeDto {
  const brandAssets = { ...theme.brandAssets };
  for (const field of ["logoUrl", "logoDarkUrl", "faviconUrl"] as const) {
    const value = brandAssets[field];
    if (value && /^uploads\/tenanttheme\/[a-f0-9]{32}_[a-z0-9_.-]+$/i.test(value)) brandAssets[field] = "/" + value;
  }
  return { ...theme, brandAssets };
}
