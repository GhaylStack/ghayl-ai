import { useAuth } from "@/auth/use-auth";
import { useTenantTheme } from "@/components/theme/use-tenant-branding";
import { safeBrandAsset, isPaletteColor, withBrandUploads, type BrandFiles, type AssetSlot } from "@/lib/branding-assets";
import { useEffect, useRef, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import type { TFunction, ParseKeys } from "i18next";
import { toast } from "sonner";
import { Loader2, Palette, RotateCcw, Save } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
import { ErrorBand, Field } from "@/components/list";
import { SettingsSection } from "@/pages/settings/settings-layout";
import {
  DEFAULT_DARK_PALETTE,
  DEFAULT_LIGHT_PALETTE,
  resetTenantTheme,
  updateTenantTheme,
  type BrandAssetsDto,
  type PaletteDto,
  type TenantThemeDto,
} from "@/api/tenants";
import { ApiRequestError } from "@/lib/api-client";
import { cn } from "@/lib/cn";

export function BrandingSettings() {
  const { user, permissionsHydrated, impersonation } = useAuth();
  if (!permissionsHydrated || !user?.tenant || !user.permissions.includes("Permissions.Tenants.ViewTheme") ||
      !user.permissions.includes("Permissions.Tenants.UpdateTheme")) return null;
  return <BrandingEditor key={JSON.stringify([user.tenant, user.id, impersonation?.actorUserId])} />;
}

function BrandingEditor() {
  const { t } = useTranslation("settings");
  const queryClient = useQueryClient();
  const { query: themeQuery, queryKey: themeQueryKey } = useTenantTheme();
  const [edited, setDraft] = useState<TenantThemeDto | null>(null);
  const [files, setFiles] = useState<BrandFiles>({});
  const draft = edited ?? themeQuery.data;
  const changeAssetFile = (slot: AssetSlot, file?: File) => {
    setFiles(previous => ({ ...previous, [slot]: file }));
  };

  const saveMutation = useMutation({
    mutationFn: async (input: { theme: TenantThemeDto; files: BrandFiles }) =>
      updateTenantTheme(await withBrandUploads(input.theme, input.files)),
    onSuccess: async () => {
      toast.success(t("branding.toastSaved"));
      await queryClient.invalidateQueries({ queryKey: themeQueryKey });
      setDraft(null);
      setFiles({});
    },
    onError: (err) => toast.error(t("branding.saveFailed"), { description: apiErr(err, t) }),
  });

  const resetMutation = useMutation({
    mutationFn: resetTenantTheme,
    onSuccess: async () => {
      toast.success(t("branding.toastReset"));
      await queryClient.invalidateQueries({ queryKey: themeQueryKey });
      setDraft(null);
      setFiles({});
    },
    onError: (err) => toast.error(t("branding.resetFailed"), { description: apiErr(err, t) }),
  });

  if (themeQuery.isLoading) {
    return (
      <SettingsSection title={t("branding.title")} icon={Palette} description={t("branding.loadingDescription")}>
        <div className="flex items-center gap-2 text-[13px] text-[var(--color-muted-foreground)]">
          <Loader2 className="size-4 animate-spin" aria-hidden />
          <span>{t("branding.loading")}</span>
        </div>
      </SettingsSection>
    );
  }

  if (themeQuery.isError) {
    return (
      <SettingsSection title={t("branding.title")} icon={Palette}>
        <ErrorBand message={apiErr(themeQuery.error, t)} />
      </SettingsSection>
    );
  }

  if (!draft) return null;

  const dirty =
    Object.values(files).some(Boolean) || (themeQuery.data && JSON.stringify(themeQuery.data) !== JSON.stringify(draft));

  const validDraft = [...Object.values(draft.lightPalette), ...Object.values(draft.darkPalette)].every(isPaletteColor)
    && [draft.brandAssets.logoUrl, draft.brandAssets.logoDarkUrl, draft.brandAssets.faviconUrl]
      .every(value => !value || safeBrandAsset(value));

  const onLight = (next: Partial<PaletteDto>) =>
    setDraft({ ...draft, lightPalette: { ...draft.lightPalette, ...next } });
  const onDark = (next: Partial<PaletteDto>) =>
    setDraft({ ...draft, darkPalette: { ...draft.darkPalette, ...next } });
  const onAssets = (next: Partial<BrandAssetsDto>) =>
    setDraft({ ...draft, brandAssets: { ...draft.brandAssets, ...next } });

  const footer = (
    <div className="flex flex-wrap items-center justify-between gap-2">
      <div className="flex items-center gap-2">
        {!dirty && !draft.brandAssets.logoUrl && !draft.brandAssets.logoDarkUrl && !draft.brandAssets.faviconUrl
          && (Object.keys(DEFAULT_LIGHT_PALETTE) as (keyof PaletteDto)[]).every(key =>
            draft.lightPalette[key]?.toUpperCase() === DEFAULT_LIGHT_PALETTE[key] &&
            draft.darkPalette[key]?.toUpperCase() === DEFAULT_DARK_PALETTE[key]) && (
          <Badge variant="outline" className="font-mono uppercase tracking-[0.14em]">
            {t("branding.badgeDefault")}
          </Badge>
        )}
        {dirty && (
          <Badge variant="warning" className="font-mono uppercase tracking-[0.14em]">
            {t("branding.badgeUnsaved")}
          </Badge>
        )}
      </div>
      <div className="flex items-center gap-2">
        <Button
          type="button"
          variant="ghost"
          onClick={() => resetMutation.mutate()}
          disabled={resetMutation.isPending || saveMutation.isPending}
          aria-label={t("branding.resetAriaLabel")}
        >
          <RotateCcw className="me-1.5 h-3.5 w-3.5" />
          {resetMutation.isPending ? t("branding.resetting") : t("branding.resetToDefaults")}
        </Button>
        <Button
          type="button"
          onClick={() => draft && saveMutation.mutate({ theme: draft, files })}
          disabled={!dirty || resetMutation.isPending || saveMutation.isPending || !validDraft}
        >
          {saveMutation.isPending ? (
            <Loader2 className="me-1.5 h-3.5 w-3.5 animate-spin" />
          ) : (
            <Save className="me-1.5 h-3.5 w-3.5" />
          )}
          {saveMutation.isPending ? t("branding.saving") : t("branding.save")}
        </Button>
      </div>
    </div>
  );

  return (
    <SettingsSection
      title={t("branding.title")}
      icon={Palette}
      description={t("branding.description")}
      footer={footer}
    >
      <fieldset disabled={resetMutation.isPending || saveMutation.isPending} className="min-w-0 space-y-6">
        <ThemePreview palette={draft.lightPalette} label={t("branding.lightPreview")} />
        <ThemePreview palette={draft.darkPalette} label={t("branding.darkPreview")} />

        <div className="grid gap-5 lg:grid-cols-2">
          <PaletteEditor
            title={t("branding.lightPalette")}
            palette={draft.lightPalette}
            onChange={onLight}
            defaults={DEFAULT_LIGHT_PALETTE}
          />
          <PaletteEditor
            title={t("branding.darkPalette")}
            palette={draft.darkPalette}
            onChange={onDark}
            defaults={DEFAULT_DARK_PALETTE}
          />
        </div>

        <BrandAssetsEditor assets={draft.brandAssets} onChange={onAssets} files={files} onFile={changeAssetFile} />
      </fieldset>
    </SettingsSection>
  );
}

// ─────────────────────────────────────────────────────────────────────────
// Palette editor — color swatches paired with hex inputs
// ─────────────────────────────────────────────────────────────────────────

const PALETTE_FIELDS: ReadonlyArray<{ key: keyof PaletteDto; labelKey: ParseKeys<"settings"> }> = [
  { key: "primary", labelKey: "branding.field.primary" },
  { key: "secondary", labelKey: "branding.field.secondary" },
  { key: "tertiary", labelKey: "branding.field.tertiary" },
  { key: "background", labelKey: "branding.field.background" },
  { key: "surface", labelKey: "branding.field.surface" },
  { key: "error", labelKey: "branding.field.error" },
  { key: "warning", labelKey: "branding.field.warning" },
  { key: "success", labelKey: "branding.field.success" },
  { key: "info", labelKey: "branding.field.info" },
];

function PaletteEditor({
  title,
  palette,
  onChange,
  defaults,
}: {
  title: string;
  palette: PaletteDto;
  onChange: (next: Partial<PaletteDto>) => void;
  defaults: PaletteDto;
}) {
  const { t } = useTranslation("settings");
  return (
    <div className="overflow-hidden rounded-xl border border-[var(--color-border)] bg-[var(--color-surface-2)]">
      <div className="flex items-center justify-between border-b border-[oklch(from_var(--color-border)_l_c_h_/_0.5)] px-4 py-2.5">
        <h4 className="text-[12.5px] font-semibold tracking-tight text-[var(--color-foreground)]">
          {title}
        </h4>
        <button
          type="button"
          className="inline-flex items-center gap-1 rounded-md px-2 py-1 text-[11px] font-medium text-[var(--color-muted-foreground)] transition-colors hover:bg-[var(--color-muted)] hover:text-[var(--color-foreground)]"
          onClick={() => onChange(defaults)}
        >
          <RotateCcw className="h-2.5 w-2.5" aria-hidden />
          {t("branding.resetPalette")}
        </button>
      </div>
      <div className="grid gap-2 p-4 sm:grid-cols-2">
        {PALETTE_FIELDS.map(({ key, labelKey }) => (
          <ColorRow
            key={key}
            label={t(labelKey)}
            value={palette[key]}
            onChange={(v) => onChange({ [key]: v } as Partial<PaletteDto>)}
          />
        ))}
      </div>
    </div>
  );
}

function ColorRow({
  label,
  value,
  onChange,
}: {
  label: string;
  value: string;
  onChange: (next: string) => void;
}) {
  const { t } = useTranslation("settings");
  const valid = isPaletteColor(value);
  return (
    <div className="flex items-center gap-2.5">
      {/* Color chip — clicking opens the native color picker */}
      <label
        className="relative grid h-8 w-8 shrink-0 cursor-pointer place-items-center overflow-hidden rounded-lg shadow-sm ring-1 ring-inset ring-[var(--color-border)]"
        style={{ backgroundColor: valid ? value : undefined }}
        title={t("branding.pickColor", { label })}
      >
        <input
          type="color"
          value={valid ? value.slice(0, 7) : "#000000"}
          onChange={(e) => onChange(e.target.value.toUpperCase())}
          className="sr-only"
          aria-label={t("branding.colorAriaLabel", { label })}
        />
      </label>
      <div className="min-w-0 flex-1">
        <div className="mb-0.5 text-[10px] font-semibold uppercase tracking-[0.12em] text-[var(--color-muted-foreground)]">
          {label}
        </div>
        <Input
          value={value}
          onChange={(e) => onChange(e.target.value.toUpperCase())}
          spellCheck={false}
          autoComplete="off"
          maxLength={9}
          aria-invalid={!valid}
          className={cn(
            "h-7 px-2 font-mono text-[11.5px]",
            !valid &&
              "border-[var(--color-destructive)]/60 focus-visible:ring-[var(--color-destructive)]/40",
          )}
        />
      </div>
    </div>
  );
}

// ─────────────────────────────────────────────────────────────────────────
// Brand assets — URL editors for logo / logo-dark / favicon
// ─────────────────────────────────────────────────────────────────────────

function BrandAssetsEditor({
  files, onFile, assets,
  onChange,
}: {
  files: BrandFiles;
  onFile: (slot: AssetSlot, file?: File) => void;
  assets: BrandAssetsDto;
  onChange: (next: Partial<BrandAssetsDto>) => void;
}) {
  const { t } = useTranslation("settings");
  return (
    <div className="overflow-hidden rounded-xl border border-[var(--color-border)] bg-[var(--color-surface-2)]">
      <div className="border-b border-[oklch(from_var(--color-border)_l_c_h_/_0.5)] px-4 py-2.5">
        <h4 className="text-[12.5px] font-semibold tracking-tight text-[var(--color-foreground)]">
          {t("branding.assets.title")}
        </h4>
        <p className="mt-0.5 text-[11.5px] leading-relaxed text-[var(--color-muted-foreground)]">
          {t("branding.assets.description")}
        </p>
      </div>
      <div className="space-y-4 p-4">
        <AssetField
          id="logo-url"
          label={t("branding.assets.logo")}
          file={files.logo}
          onFile={file => { onFile("logo", file); if (file) onChange({ logoUrl: null }); }}
          value={assets.logoUrl ?? ""}
          onChange={(v) => {
            onFile("logo");
            onChange({ logoUrl: v || null, deleteLogo: v.length === 0 });
          }}
        />
        <AssetField
          id="logo-dark-url"
          label={t("branding.assets.logoDark")}
          file={files.logoDark}
          onFile={file => { onFile("logoDark", file); if (file) onChange({ logoDarkUrl: null }); }}
          value={assets.logoDarkUrl ?? ""}
          onChange={(v) => {
            onFile("logoDark");
            onChange({ logoDarkUrl: v || null, deleteLogoDark: v.length === 0 });
          }}
        />
        <AssetField
          id="favicon-url"
          label={t("branding.assets.favicon")}
          file={files.favicon}
          onFile={file => { onFile("favicon", file); if (file) onChange({ faviconUrl: null }); }}
          value={assets.faviconUrl ?? ""}
          onChange={(v) => {
            onFile("favicon");
            onChange({ faviconUrl: v || null, deleteFavicon: v.length === 0 });
          }}
        />
      </div>
    </div>
  );
}

function AssetField({ id, label, value, onChange, file, onFile }: {
  id: string;
  label: string;
  value: string;
  onChange: (next: string) => void;
  file?: File;
  onFile: (file?: File) => void;
}) {
  const { t } = useTranslation("settings");
  const picker = useRef<HTMLInputElement>(null);
  useEffect(() => {
    if (!file && picker.current) picker.current.value = "";
  }, [file]);
  const image = useRef<HTMLImageElement>(null);
  useEffect(() => {
    if (!file || !image.current) return;
    const url = URL.createObjectURL(file);
    image.current.src = url;
    return () => URL.revokeObjectURL(url);
  }, [file]);
  const src = safeBrandAsset(value);
  return (
    <Field id={id} label={label}>
      <div className="flex flex-wrap items-center gap-2">
        <Input id={id} value={value} onChange={e => onChange(e.target.value)}
          placeholder={t("branding.assets.placeholder")} aria-invalid={!!value && !safeBrandAsset(value)}
          spellCheck={false} autoComplete="off" className="font-mono text-[12.5px]" />
        <input ref={picker} type="file" aria-label={t("branding.assets.upload", { label })}
          accept=".png,.jpg,.jpeg,.ico" onChange={event => {
            const selected = event.target.files?.[0];
            if (!selected) return;
            if (!/\.(?:png|jpe?g|ico)$/i.test(selected.name) || !selected.size || selected.size > 5 * 1024 * 1024) {
              toast.error(t("branding.assets.invalidFile"));
              event.target.value = "";
              return;
            }
            onFile(selected);
          }} />
        {value && !src && <span role="alert">{t("branding.assets.invalidOrigin")}</span>}
        {(file || src) && <img key={file ? "upload" : "url"} ref={image} src={file ? undefined : src} alt="" referrerPolicy="no-referrer" className="h-9 w-9 shrink-0 object-contain" />}
      </div>
    </Field>
  );
}

// ─────────────────────────────────────────────────────────────────────────
// Live preview — shows how primary-action buttons + surface tokens render
// ─────────────────────────────────────────────────────────────────────────

function ThemePreview({ palette, label }: { palette: PaletteDto; label: string }) {
  const { t } = useTranslation("settings");
  if (!Object.values(palette).every(isPaletteColor)) return null;
  return (
    <div
      className="overflow-hidden rounded-xl border border-[var(--color-border)]"
      style={{ backgroundColor: palette.background }}
    >
      {/* Preview header bar */}
      <div
        className="flex items-center justify-between border-b px-4 py-2"
        style={{
          borderColor: `${palette.surface}55`,
          backgroundColor: palette.surface,
        }}
      >
        <span
          className="text-[11px] font-semibold uppercase tracking-[0.12em] opacity-60"
          style={{ color: palette.secondary }}
        >
          {label}
        </span>
        <span
          className="rounded-full px-2 py-0.5 text-[10px] font-medium uppercase tracking-[0.1em]"
          style={{ backgroundColor: palette.success, color: palette.surface }}
        >
          {t("branding.preview.live")}
        </span>
      </div>

      {/* Preview body */}
      <div className="p-4">
        <div className="rounded-xl p-4" style={{ backgroundColor: palette.surface }}>
          <div className="mb-3 flex items-center justify-between gap-2">
            <span
              className="text-[13px] font-semibold"
              style={{ color: palette.secondary }}
            >
              {t("branding.preview.samplePage")}
            </span>
            <span
              className="rounded-full px-2 py-0.5 text-[10px] font-medium uppercase tracking-[0.1em]"
              style={{ backgroundColor: palette.success, color: palette.surface }}
            >
              {t("branding.preview.active")}
            </span>
          </div>
          <p
            className="mb-4 text-[12.5px] leading-relaxed"
            style={{ color: palette.secondary, opacity: 0.72 }}
          >
            {t("branding.preview.body")}
          </p>
          <div className="flex flex-wrap gap-2">
            {/* Primary action */}
            <span
              className="inline-flex items-center rounded-lg px-3 py-1.5 text-xs font-medium shadow-sm"
              style={{ backgroundColor: palette.primary, color: palette.surface }}
            >
              {t("branding.preview.primaryAction")}
            </span>
            {/* Outline secondary */}
            <span
              className="inline-flex items-center rounded-lg border px-3 py-1.5 text-xs font-medium"
              style={{
                borderColor: palette.primary,
                color: palette.primary,
                backgroundColor: "transparent",
              }}
            >
              {t("branding.preview.secondary")}
            </span>
            {/* Warning pill */}
            <span
              className="inline-flex items-center rounded-lg px-2.5 py-1 text-[10.5px] font-mono font-medium uppercase tracking-[0.1em]"
              style={{ backgroundColor: palette.warning, color: palette.background }}
            >
              {t("branding.preview.warn")}
            </span>
            {/* Error pill */}
            <span
              className="inline-flex items-center rounded-lg px-2.5 py-1 text-[10.5px] font-mono font-medium uppercase tracking-[0.1em]"
              style={{ backgroundColor: palette.error, color: palette.surface }}
            >
              {t("branding.preview.error")}
            </span>
          </div>
        </div>
      </div>
    </div>
  );
}

function apiErr(err: unknown, t: TFunction<"settings">): string {
  if (err instanceof ApiRequestError) {
    return err.problem?.detail ?? err.problem?.title ?? err.message;
  }
  if (err instanceof Error) return err.message;
  return t("branding.unknownError");
}
