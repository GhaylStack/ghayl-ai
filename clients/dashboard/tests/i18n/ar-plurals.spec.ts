import { expect, test } from "@playwright/test";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const localesDir = path.resolve(here, "../../src/locales/ar-OM");
const PLURAL_FORMS = ["zero", "one", "two", "few", "many", "other"] as const;

test.describe("ar-OM plural forms", () => {
  test("Intl.PluralRules(ar-OM) maps 0/1/2/3/11/100 to six categories", () => {
    const pr = new Intl.PluralRules("ar-OM");
    expect(pr.select(0)).toBe("zero");
    expect(pr.select(1)).toBe("one");
    expect(pr.select(2)).toBe("two");
    expect(pr.select(3)).toBe("few");
    expect(pr.select(11)).toBe("many");
    expect(pr.select(100)).toBe("other");
  });

  test("every ar-OM plural family has all six forms", () => {
    const files = fs.readdirSync(localesDir).filter((f) => f.endsWith(".json"));
    const families = new Map<string, Set<string>>();
    for (const file of files) {
      const json = JSON.parse(fs.readFileSync(path.join(localesDir, file), "utf8")) as Record<string, string>;
      for (const key of Object.keys(json)) {
        const m = key.match(/^(.*)_(zero|one|two|few|many|other)$/);
        if (!m) continue;
        const id = `${file}::${m[1]}`;
        const set = families.get(id) ?? new Set<string>();
        set.add(m[2]);
        families.set(id, set);
      }
    }

    const incomplete = [...families.entries()]
      .filter(([, forms]) => PLURAL_FORMS.some((f) => !forms.has(f)))
      .map(([id, forms]) => `${id} missing ${PLURAL_FORMS.filter((f) => !forms.has(f)).join(",")}`);

    expect(incomplete, `Incomplete plural families (${incomplete.length}/${families.size})`).toEqual([]);
  });
});
