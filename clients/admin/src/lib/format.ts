import i18n from "@/i18n";
import { isArabic, regionalDate, regionalDateFormatter, regionalMoney, regionalNumber } from "@/lib/regional";

/**
 * Locale-aware formatting helpers built on the platform `Intl` APIs. The active
 * UI locale (`i18n.resolvedLanguage`, the language the text is in) is the default so formatted numbers, currency and
 * dates track the language switcher without every call site threading a locale.
 * Pass an explicit `locale` to override (e.g. rendering a fixed-locale export).
 */

// Active UI locale, guarded for the window before i18n has initialized.
const resolveLocale = (locale?: string): string => locale ?? i18n.resolvedLanguage ?? "en-US";

export function formatNumber(value: number, locale?: string): string {
  return regionalNumber(value, resolveLocale(locale));
}

export function formatCurrency(amount: number, currency: string, locale?: string): string {
  return regionalMoney(amount, currency, resolveLocale(locale));
}

/** Date and time under the active UI locale. `toLocaleString()` with no argument uses the
 *  browser's locale instead, which puts 5/23/2026 next to Portuguese labels. */
export function formatDateTime(iso?: string | null, locale?: string): string {
  if (!iso) return "—";
  const date = new Date(iso);
  return Number.isNaN(date.getTime())
    ? iso
    : isArabic(resolveLocale(locale))
      ? `${regionalDate(date, resolveLocale(locale))} · ${formatTime(iso, locale)}`
      : regionalDateFormatter(resolveLocale(locale), { dateStyle: "short", timeStyle: "medium" }).format(date);
}

/** Time of day under the active UI locale. */
export function formatTime(iso?: string | null, locale?: string): string {
  if (!iso) return "—";
  const date = new Date(iso);
  return Number.isNaN(date.getTime())
    ? iso
    : regionalDateFormatter(resolveLocale(locale), { timeStyle: "medium" }).format(date);
}

export function formatDate(iso?: string | null, locale?: string): string {
  if (!iso) return "—";
  const date = new Date(iso);
  return Number.isNaN(date.getTime())
    ? iso
    : regionalDate(date, resolveLocale(locale));
}
