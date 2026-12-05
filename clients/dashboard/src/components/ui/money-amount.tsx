import { useTranslation } from "react-i18next";
import { formatMoney } from "@/lib/list-helpers";
import { omrNumber } from "@/lib/regional";

/** Visual money display. Keep the ISO code and three-decimal numeral together in both writing directions. */
export function MoneyAmount({ amount, currency }: { amount: number; currency: string }) {
  const { i18n } = useTranslation();
  const locale = i18n.resolvedLanguage;
  if (currency.toUpperCase() !== "OMR") return <bdi>{formatMoney(amount, currency, locale)}</bdi>;
  return (
    <bdi dir="ltr" className="inline-flex items-center gap-[0.3em] whitespace-nowrap tabular-nums" data-currency="OMR">
      <span>OMR</span>
      <span>{omrNumber(amount, locale)}</span>
    </bdi>
  );
}
