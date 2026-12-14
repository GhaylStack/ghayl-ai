import { useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { ChevronDown, ChevronUp } from "lucide-react";
import type { DocumentSection } from "@/api/knowledge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

// Fold only the local search index. Keep the source, including diacritics, intact.
function searchText(value: string) {
  return value.normalize("NFKC").toLowerCase()
    .replace(/[\u0640\u064b-\u065f\u0670]/g, "")
    .replace(/[أإآٱ]/g, "ا")
    .replace(/[٠-٩۰-۹]/g, (digit) => String(digit.charCodeAt(0) & 15));
}

export function TranscriptReader({ sections }: { sections: DocumentSection[] }) {
  const { t } = useTranslation("meetings");
  const input = useRef<HTMLInputElement>(null);
  const [query, setQuery] = useState("");
  const [cursor, setCursor] = useState(0);
  const index = useMemo(() => sections.map((part) => searchText(part.section + " " + part.text)), [sections]);
  const matches = useMemo(() => {
    const words = searchText(query).split(/\s+/).filter(Boolean);
    if (!words.length) return null;
    return index.flatMap((line, i) => words.every((word) => line.includes(word)) ? [i] : []);
  }, [query, index]);
  const total = matches?.length ?? 0;
  const position = cursor < total ? cursor : 0;
  const current = matches?.[position];
  const move = (step: number) => {
    if (total) setCursor((position + step + total) % total);
  };
  const update = (value: string) => { setQuery(value); setCursor(0); };
  const start = current === undefined ? 0 : Math.max(0, current - 1);
  const rows = current === undefined ? sections : sections.slice(start, current + 2);
  return (
    <>
      <div className="transcript-search">
        <label htmlFor="transcript-find">{t("find")}</label>
        <Input id="transcript-find" ref={input} type="search" dir="auto" maxLength={160} value={query}
          autoComplete="off" spellCheck={false} autoCapitalize="off" aria-describedby="transcript-help"
          onChange={(event) => update(event.target.value)} onKeyDown={(event) => {
            if (event.nativeEvent.isComposing) return;
            if (event.key === "Enter") { event.preventDefault(); move(event.shiftKey ? -1 : 1); }
            if (event.key === "Escape" && query) { event.preventDefault(); event.stopPropagation(); update(""); }
          }} />
        <p className="meetings-footnote" id="transcript-help">{t("findHelp")}</p>
        <div className="transcript-controls">
          <span role="status" aria-atomic="true">{matches !== null && (total
            ? t("matchPosition", { current: position + 1, total }) : t("noMatch"))}</span>
          {total > 1 && <>
            <Button variant="outline" size="icon" aria-label={t("previousMatch")} onClick={() => move(-1)}><ChevronUp aria-hidden /></Button>
            <Button variant="outline" size="icon" aria-label={t("nextMatch")} onClick={() => move(1)}><ChevronDown aria-hidden /></Button>
          </>}
          {query && <Button variant="ghost" size="sm" onClick={() => { update(""); input.current?.focus(); }}>{t("clearSearch")}</Button>}
        </div>
      </div>
      {matches?.length !== 0 && (
        // eslint-disable-next-line jsx-a11y/no-noninteractive-tabindex -- Keyboard users must be able to scroll this bounded reading region.
        <div tabIndex={0} className="meetings-transcript" data-testid="meeting-transcript"
          key={current ?? "all"} role="region" aria-label={t("transcriptTitle")}>
          {rows.map((part, i) => <article key={part.chunkId} aria-current={start + i === current || undefined}>
            <h4><bdi dir="ltr">{part.section}</bdi>{start + i === current && <span>{t("matchedPassage")}</span>}</h4>
            <p dir="auto">{part.text}</p>
          </article>)}
        </div>
      )}
    </>
  );
}
