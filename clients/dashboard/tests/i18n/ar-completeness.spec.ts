import { expect, test } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const localesDir = path.resolve(here, "../../src/locales");

const TECHNICAL = new Set([
  "root",
  "Root",
  "Webhooks",
  "SKU",
  "API",
  "ID",
  "URL",
  "IP",
  "CPU",
  "JWT",
  "ETag",
  "SSE",
  "CSV",
  "PDF",
  "PNG",
  "HTTP",
  "HTTPS",
  "JSON",
  "N/A",
  "UTC",
  "Aa",
  "token",
  "email",
  "tenant",
  "English (US)",
  "Português (BR)",
  "Acme Corp",
  "Acme Goods",
  "Ada",
  "Lovelace",
  "ada.lovelace",
  "api.identity.RegisterUser",
]);

const TECHNICAL_PATTERNS = [
  /^https?:\/\/\S+$/,
  /^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$/,
  /^HTTP \{\{code\}\}$/,
  /^\{\{value\}\} \/ 500 ms$/,
  /^[A-Z0-9][A-Z0-9._:-]{2,}$/, // technical tokens/placeholders like ACM-TS-001, api.identity.RegisterUser
  /^0HM/i,
];

function isAllowedEnglishCopy(value: string): boolean {
  const s = value.trim();
  if (TECHNICAL.has(s)) return true;
  if (TECHNICAL_PATTERNS.some((p) => p.test(s))) return true;
  const withoutPlaceholders = s
    .replace(/\{\{[^}]+\}\}/g, "")
    .replace(/\{[^}]+\}/g, "");
  if (!/[A-Za-z]{2,}/.test(withoutPlaceholders)) return true;
  return false;
}

function readJson(file: string): Record<string, string> {
  return JSON.parse(fs.readFileSync(file, "utf8")) as Record<string, string>;
}

test.describe("ar-OM completeness", () => {
  test("ar-OM catalogs do not leave untranslated English copies", () => {
    const enDir = path.join(localesDir, "en-US");
    const arDir = path.join(localesDir, "ar-OM");
    const files = fs.readdirSync(enDir).filter((f) => f.endsWith(".json"));
    const violations: string[] = [];

    for (const file of files) {
      const en = readJson(path.join(enDir, file));
      const ar = readJson(path.join(arDir, file));
      for (const [key, enValue] of Object.entries(en)) {
        const arValue = ar[key];
        if (typeof arValue !== "string" || typeof enValue !== "string") continue;
        if (arValue === enValue && /[A-Za-z]{2,}/.test(enValue) && !isAllowedEnglishCopy(enValue)) {
          violations.push(`${file}::${key}`);
        }
      }
    }

    expect(violations, `Untranslated ar-OM keys (${violations.length})`).toEqual([]);
  });
});
