import { expect, test } from "@playwright/test";

test("regional defaults, Latin digits, OMR precision, Oman phone and unchanged foreign currencies", async ({ page }) => {
  await page.goto("/login?culture=ar-OM");
  await expect(page.locator("html")).toHaveAttribute("lang", "ar-OM");
  const actual = await page.evaluate(async () => {
    const regionalUrl = "/src/lib/regional.ts";
    const i18nUrl = "/src/i18n.ts";
    const r = await import(/* @vite-ignore */ regionalUrl);
    const i = (await import(/* @vite-ignore */ i18nUrl)).default;
    return {
      defaultCurrency: r.defaultCurrency(),
      callingCode: r.defaultCallingCode(),
      numbers: r.regionalNumber(1234.5, "ar-OM"),
      amount: r.omrNumber(1250.5, "ar-OM"),
      dollar: r.regionalMoney(1250.5, "USD", "en-US"),
      brazil: r.regionalMoney(1250.5, "BRL", "pt-BR"),
      date: r.regionalDate(new Date("2026-12-01T20:01:00Z"), "ar-OM"),
      time: r.regionalDateFormatter("ar-OM", { hour: "2-digit", minute: "2-digit" }).format(new Date("2026-12-01T20:01:00Z")),
      plural: i.t("unit.item", { count: 1234 }),
      oman: r.normalizePhone("91234567"),
      pasted: r.normalizePhone("٩١٢٣٤٥٦٧"),
      international: r.normalizePhone("+44 7700 900123"),
      empty: r.normalizePhone("+968") ?? null,
      invalid: r.validPhone("1234567"),
      step: r.currencyStep("OMR"),
      mixed: r.commonCurrency(["OMR", "USD"]),
      canTopupOmr: r.canRequestTopup("OMR"),
      canTopupOmrWithServerSupport: r.canRequestTopup("OMR", true),
      canTopupUsd: r.canRequestTopup("USD"),
    };
  });
  expect(actual.defaultCurrency).toBe("OMR");
  expect(actual.callingCode).toBe("+968");
  expect(actual.numbers).toBe("1,234.5");
  expect(actual.amount).toBe("1,250.500");
  expect(actual.dollar).toBe("$1,250.50");
  expect(actual.brazil).toContain("1.250,50");
  expect(actual.date).toBe("02/12/2026");
  expect(actual.time).toBe("00:01");
  expect(actual.plural).toContain("1,234");
  expect(actual.plural).not.toMatch(/[٠-٩۰-۹]/);
  expect(actual.oman).toBe("+96891234567");
  expect(actual.pasted).toBe(actual.oman);
  expect(actual.international).toBe("+447700900123");
  expect(actual.empty).toBeNull();
  expect(actual.invalid).toBe(false);
  expect(actual.step).toBe("0.001");
  expect(actual.mixed).toBeNull();
  expect(actual.canTopupOmr).toBe(false);
  expect(actual.canTopupOmrWithServerSupport).toBe(true);
  expect(actual.canTopupUsd).toBe(true);
});
