// GhaylAI deployment-level presentation defaults. No financial data is converted.
export type RegionalSettings = { defaultCurrency: string; callingCode: string; timeZone: string; walletCurrencyAware: boolean };
const defaults: RegionalSettings = { defaultCurrency: "OMR", callingCode: "+968", timeZone: "Asia/Muscat", walletCurrencyAware: true };
let settings = { ...defaults };

export function configureRegional(value?: Partial<RegionalSettings> | null): void {
  const currency = value?.defaultCurrency;
  const code = value?.callingCode;
  let timeZone = defaults.timeZone;
  if (typeof value?.timeZone === "string") {
    try {
      new Intl.DateTimeFormat("en-US", { timeZone: value.timeZone });
      timeZone = value.timeZone;
    } catch { /* retain a valid deployment default */ }
  }
  settings = {
    defaultCurrency: typeof currency === "string" && /^[A-Z]{3}$/.test(currency) ? currency : defaults.defaultCurrency,
    callingCode: typeof code === "string" && /^\+[1-9]\d{0,2}$/.test(code) ? code : defaults.callingCode,
    timeZone,
    walletCurrencyAware: value?.walletCurrencyAware !== false,
  };
}
export const defaultCurrency = () => settings.defaultCurrency;
/** Legacy servers implicitly use USD. Non-USD is enabled only by the actual wallet response. */
export const canRequestTopup = (currency: string, supportsCurrencyAwareTopups = false) =>
  currency === "USD" || (settings.walletCurrencyAware && supportsCurrencyAwareTopups);
export const defaultCallingCode = () => settings.callingCode;
export const phonePlaceholder = () => `${defaultCallingCode()} ${defaultCallingCode() === "+968" ? "9XXXXXXX" : "…"}`;
export const isArabic = (locale?: string) => /^ar(?:-|$)/i.test(locale ?? "");

export function latinDigits(value: string): string {
  return value.replace(/[\u0660-\u0669\u06F0-\u06F9]/g, ch => String(ch.charCodeAt(0) & 15));
}

/** Only normalize a new/explicitly edited contact number; never reformat an untouched stored number.
 *  E.164 shape validation, not a claim that a number is allocated or reachable.
 *  Bare national numbers are accepted for Oman (8 digits); other countries use +international.
 */
export function normalizePhone(value?: string | null): string | undefined {
  const raw = latinDigits(value ?? "").trim();
  if (!raw || raw === settings.callingCode) return undefined;
  const compact = raw.replace(/[\s().-]/g, "").replace(/^00/, "+");
  if (!compact.startsWith("+") && settings.callingCode === "+968" && /^\d{8}$/.test(compact)) return `+968${compact}`;
  if (compact.startsWith("+968") && !/^\+968\d{8}$/.test(compact)) throw new RangeError("Invalid Oman contact number");
  if (!/^\+[1-9]\d{6,14}$/.test(compact)) throw new RangeError("Invalid international contact number");
  return compact;
}
export function validPhone(value?: string | null): boolean {
  try { normalizePhone(value); return true; } catch { return false; }
}

// Bound memory when a deployment uses many locale/currency combinations.
// Cache formatters only, never the amounts, dates or rendered tenant data.
function reuseFormatter<T>(cache: Map<string, T>, key: string, create: () => T): T {
  const existing = cache.get(key);
  if (existing !== undefined) return existing;
  const formatter = create();
  if (cache.size >= 64) cache.clear();
  cache.set(key, formatter);
  return formatter;
}

const numbers = new Map<string, Intl.NumberFormat>();
const dates = new Map<string, Intl.DateTimeFormat>();

function numberFormatter(locale: string, options: Intl.NumberFormatOptions) {
  return reuseFormatter(numbers, JSON.stringify([locale, options]), () => new Intl.NumberFormat(locale, options));
}

export function regionalNumber(value: number, locale?: string, options: Intl.NumberFormatOptions = {}): string {
  return numberFormatter(locale ?? "en-US", { ...options, numberingSystem: "latn" }).format(value);
}
export function omrNumber(amount: number, locale?: string): string {
  return regionalNumber(amount, locale, { minimumFractionDigits: 3, maximumFractionDigits: 3 });
}
/** Text-only contexts (copy/export, toast and select labels) retain explicit ISO code. */
export function regionalMoney(amount: number, currency: string, locale?: string): string {
  if (currency.toUpperCase() === "OMR") return `OMR ${omrNumber(amount, locale)}`;
  try { return regionalNumber(amount, locale, { style: "currency", currency }); }
  catch { return `${amount.toFixed(2)} ${currency}`; }
}
export function currencyStep(currency: string): string {
  if (currency.toUpperCase() === "OMR") return "0.001";
  try {
    const digits = numberFormatter("en-US", { style: "currency", currency }).resolvedOptions().maximumFractionDigits ?? 2;
    return (10 ** -digits).toString();
  } catch { return "0.01"; }
}
/** No addition or averaging of unlike currencies. */
export function commonCurrency(currencies: readonly string[]): string | null {
  if (!currencies.length) return defaultCurrency();
  const first = currencies[0];
  return currencies.every(c => c === first) ? first : null;
}

export function regionalDateFormatter(locale: string | undefined, options: Intl.DateTimeFormatOptions): Intl.DateTimeFormat {
  // hour12 takes precedence over hourCycle, so remove it when time is displayed.
  const { hour12: _hour12, ...rest } = options;
  void _hour12;
  const hasTime = options.hour !== undefined || options.timeStyle !== undefined || options.minute !== undefined || options.second !== undefined;
  const format: Intl.DateTimeFormatOptions = {
    ...rest, numberingSystem: "latn", calendar: "gregory", timeZone: settings.timeZone,
    ...(hasTime ? { hourCycle: "h23" as const } : {}),
  };
  const language = locale ?? "en-US";
  return reuseFormatter(dates, JSON.stringify([language, format]), () => new Intl.DateTimeFormat(language, format));
}
/** Arabic uses DD/MM/YYYY; existing English/Portuguese date vocabulary remains intact. */
export function regionalDate(date: Date, locale?: string): string {
  if (isArabic(locale)) {
    const parts = regionalDateFormatter("en-GB", { day: "2-digit", month: "2-digit", year: "numeric" }).formatToParts(date);
    const part = (name: string) => parts.find(p => p.type === name)?.value ?? "";
    return `${part("day")}/${part("month")}/${part("year")}`;
  }
  return regionalDateFormatter(locale, { month: "short", day: "2-digit", year: "numeric" }).format(date);
}
/** Stable day bucket in the same timezone used to display a timestamp. */
export function regionalDayKey(date: Date): string {
  const parts = regionalDateFormatter("en-GB", { day: "2-digit", month: "2-digit", year: "numeric" }).formatToParts(date);
  const part = (name: string) => parts.find(p => p.type === name)?.value ?? "";
  return `${part("year")}-${part("month")}-${part("day")}`;
}
export function regionalHour(date: Date): number {
  return Number(regionalDateFormatter("en-GB", { hour: "2-digit" }).formatToParts(date).find(p => p.type === "hour")?.value);
}
