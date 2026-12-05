import { readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import { expect, test } from "@playwright/test";

// en-US is the source catalog; translated catalogs may lag behind it. A
// key (or a whole namespace file) a translation lacks is fine: it renders in English at
// runtime (fallback-chain.spec.ts). What breaks the UI is a translated key nothing
// renders (an orphan, usually a renamed or deleted en-US key) and a translation
// whose placeholders drift from the English, so those two fail here.
const localeDir = (locale: string) =>
  path.resolve(process.cwd(), "src/locales", locale);

const load = (locale: string, ns: string): Record<string, string> =>
  JSON.parse(readFileSync(`${localeDir(locale)}/${ns}.json`, "utf8"));

// A contributor who adds a namespace without a translation ships no translation file at all.
const loadTranslation = (locale: string, ns: string): Record<string, string> => {
  try {
    return load(locale, ns);
  } catch (error) {
    if ((error as NodeJS.ErrnoException).code === "ENOENT") return {};
    throw error;
  }
};

const catalogFiles = (locale: string): string[] =>
  readdirSync(localeDir(locale))
    .filter((f) => f.endsWith(".json"))
    .map((f) => f.replace(/\.json$/, ""))
    .sort();

// One entry per shipped namespace. Add new namespaces here as each wave lands.
const NAMESPACES = ["common", "auth", "settings", "identity", "overview", "subscription", "activity", "catalog", "tickets", "files", "audits", "commandPalette", "notifications", "system", "chat", "health", "organizations", "workflows", "reports"];
const translatedLocales = ["pt-BR", "ar-OM"];
const PLURAL_SUFFIXES = ["zero", "one", "two", "few", "many", "other"] as const;

const isLegitimatePluralVariant = (key: string, en: Record<string, string>): boolean => {
  const m = key.match(/^(.*)_(zero|one|two|few|many|other)$/);
  if (!m) return false;
  const base = m[1];
  return PLURAL_SUFFIXES.some((suffix) => `${base}_${suffix}` in en);
};

test.describe("i18n catalog parity", () => {
  test("the namespace list covers every catalog file on disk", () => {
    expect(catalogFiles("en-US")).toEqual([...NAMESPACES].sort());
  });

  for (const locale of translatedLocales) {
    test(`every ${locale} catalog file has an en-US counterpart`, () => {
      expect(catalogFiles(locale).filter((ns) => !NAMESPACES.includes(ns))).toEqual([]);
    });
  }

  for (const locale of translatedLocales) {
    for (const ns of NAMESPACES) {
      test(`${ns}: ${locale} has no key en-US lacks (except legitimate plural forms)`, () => {
        const en = load("en-US", ns);
        const orphans = Object.keys(loadTranslation(locale, ns)).filter(
          (key) => !(key in en) && !isLegitimatePluralVariant(key, en),
        );
        expect(orphans).toEqual([]);
      });
    }
  }

  const placeholders = (value: string): string[] =>
    [...value.matchAll(/{{\s*([^},]+?)\s*(?:,[^}]*)?}}/g)].map((m) => m[1]).sort();

  for (const locale of translatedLocales) {
    for (const ns of NAMESPACES) {
      test(`${ns}: en-US and ${locale} interpolate the same variables`, () => {
        const en = load("en-US", ns);
        const tr = loadTranslation(locale, ns);
        const divergent: Array<{ key: string; en: string[]; tr: string[] }> = [];

        for (const key of Object.keys(tr)) {
          if (typeof tr[key] !== "string") continue;
          let refKey = key;
          if (!(key in en)) {
            if (!isLegitimatePluralVariant(key, en)) continue;
            const base = key.replace(/_(zero|one|two|few|many|other)$/, "");
            refKey = [`${base}_other`, `${base}_one`, `${base}_many`].find((k) => k in en) ?? key;
          }
          if (!(refKey in en) || typeof en[refKey] !== "string") continue;
          const a = placeholders(en[refKey]);
          const b = placeholders(tr[key]);
          if (a.join("|") !== b.join("|")) divergent.push({ key, en: a, tr: b });
        }

        expect(divergent).toEqual([]);
      });
    }
  }
});
