import { useState } from "react";
import { Link } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { FolderTree, Layers, Plus } from "lucide-react";
import type { Capabilities, Unit, UnitPage, UnitType } from "@/api/organizations";
import { Combobox, EntityListCard, EntityPageHeader, EntityPager, EntitySearch, ErrorBand } from "@/components/list";
import { Button } from "@/components/ui/button";
import { describe } from "@/lib/list-helpers";
import { useOrganizations } from "./hooks";
import { UnitEditor, type Editor } from "./unit-editor";

function UnitTree({ units, label }: { units: Unit[]; label: (unit: Unit) => string }) {
  const byParent = new Map<string | null, Unit[]>();
  for (const unit of units) {
    const group = byParent.get(unit.parentId) ?? [];
    group.push(unit);
    byParent.set(unit.parentId, group);
  }
  function branch(parent: string | null, depth: number) {
    return <ul className={depth ? "ms-5 border-s ps-3" : ""}>{byParent.get(parent)?.map(u => {
      const link = <Link className="font-medium hover:underline" to={`/organizations/units/${u.id}`}>{label(u)}</Link>;
      return <li key={u.id} className="py-1.5">{byParent.has(u.id) ?
        <details open={depth < 2}><summary className="cursor-pointer">{link}</summary>{branch(u.id, depth + 1)}</details> :
        <div className="flex items-center gap-2"><FolderTree size={16} aria-hidden />{link}</div>}</li>;
    })}</ul>;
  }
  return branch(null, 0);
}

export function Structure({ typesOnly }: { typesOnly: boolean }) {
  const { t, i18n } = useTranslation("organizations");
  const [editor, setEditor] = useState<Editor | null>(null);
  const [search, setSearch] = useState("");
  const [type, setType] = useState<string | null>(null);
  const [status, setStatus] = useState<string | null>(null);
  const [list, setList] = useState(false);
  const [page, setPage] = useState(1);
  const showList = list || !!(search || type || status);
  const params = new URLSearchParams({ pageNumber: String(page), pageSize: "25" });
  if (search) params.set("search", search);
  if (type) params.set("typeId", type);
  if (status) params.set("isActive", status);
  const types = useOrganizations<UnitType[]>("types");
  const caps = useOrganizations<Capabilities>("capabilities");
  const tree = useOrganizations<Unit[]>("units/tree", !typesOnly && !showList);
  const result = useOrganizations<UnitPage>(`units?${params}`, !typesOnly && showList);
  const current = typesOnly ? types : showList ? result : tree;
  const label = (item: UnitType) => i18n.language.startsWith("ar") && item.arabicName || item.name;
  return <div className="space-y-4">
    <EntityPageHeader icon={typesOnly ? Layers : FolderTree} title={t(typesOnly ? "types" : "structure")}>
      <Button asChild variant="outline"><Link to={typesOnly ? "/organizations" : "/organizations/types"}>{t(typesOnly ? "structure" : "types")}</Link></Button>
      {caps.data?.manageRoots && <Button disabled={!typesOnly && !types.data?.length} onClick={() => setEditor({ mode: typesOnly ? "type" : "unit" })}>
        <Plus />{t(typesOnly ? "newType" : "newUnit")}</Button>}
    </EntityPageHeader>
    {!typesOnly && <>
      <EntitySearch value={search} onChange={v => { setSearch(v); setPage(1); }} placeholder={t("search")} />
      <div className="flex flex-wrap items-center gap-2">
        <Combobox variant="filter" label={t("type")} value={type} clearable onChange={v => { setType(v); setPage(1); }}
          options={(types.data ?? []).map(x => ({ value: x.id, label: label(x) }))} />
        <Combobox variant="filter" label={t("status")} value={status} clearable onChange={v => { setStatus(v); setPage(1); }}
          options={[{ value: "true", label: t("active") }, { value: "false", label: t("inactive") }]} />
        <Button variant="outline" onClick={() => { setList(!showList); setSearch(""); setType(null); setStatus(null); setPage(1); }}>{t(showList ? "tree" : "list")}</Button>
      </div>
    </>}
    {current.error ? <ErrorBand message={describe(current.error)} /> : current.isPending ? <p>{t("loading")}</p> :
      <EntityListCard className="p-4">
        {typesOnly ? (types.data?.length ? types.data.map(x => <div key={x.id} className="flex items-center justify-between border-b py-2 last:border-0">
          <span>{label(x)}</span>{caps.data?.manageRoots && <Button variant="ghost" onClick={() => setEditor({ mode: "type", type: x })}>{t("edit")}</Button>}</div>) : t("empty")) :
          showList ? (result.data?.items.length ? result.data.items.map(u => <div key={u.id} className="flex items-center justify-between border-b py-3 last:border-0">
            <Link className="font-semibold hover:underline" to={`/organizations/units/${u.id}`}>{label(u)}</Link>
            <span>{u.code} · {t(u.isActive ? "active" : "inactive")}</span></div>) : t("empty")) :
          tree.data?.length ? <UnitTree units={tree.data} label={label} /> : t("empty")}
      </EntityListCard>}
    {!typesOnly && showList && result.data && <EntityPager page={page} totalPages={Math.max(1, Math.ceil(result.data.totalCount / 25))}
      hasPrev={page > 1} hasNext={page * 25 < result.data.totalCount} onPrev={() => setPage(p => p - 1)} onNext={() => setPage(p => p + 1)} />}
    {editor && <UnitEditor editor={editor} types={types.data ?? []} tree={[]} close={() => setEditor(null)} />}
  </div>;
}
