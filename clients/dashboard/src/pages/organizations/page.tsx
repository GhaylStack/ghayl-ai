import { useState } from "react";
import { Link, useLocation, useParams } from "react-router-dom";
import { useTranslation } from "react-i18next";
import { FolderTree } from "lucide-react";
import { useAuth } from "@/auth/use-auth";
import type { Capabilities, Change, Unit, UnitType } from "@/api/organizations";
import { EntityListCard, EntityPageHeader, ErrorBand } from "@/components/list";
import { Button } from "@/components/ui/button";
import { describe, formatDateTimeMono } from "@/lib/list-helpers";
import { useOrganizationWrite, useOrganizations } from "./hooks";
import { Assignments } from "./assignments";
import { Structure } from "./structure";
import { UnitEditor, type Editor } from "./unit-editor";

function Details({ id, section }: { id: string; section: string }) {
  const { t, i18n } = useTranslation("organizations");
  const [editor, setEditor] = useState<Editor | null>(null);
  const unit = useOrganizations<Unit>(`units/${id}`);
  const caps = useOrganizations<Capabilities>(`capabilities?unitId=${id}`);
  const types = useOrganizations<UnitType[]>("types");
  const tree = useOrganizations<Unit[]>("units/tree", editor?.mode === "move");
  const history = useOrganizations<Change[]>(`units/${id}/history`, section === "history" && !!unit.data);
  const write = useOrganizationWrite();
  if (unit.error) return <ErrorBand message={describe(unit.error)} />;
  if (!unit.data) return <p>{t("loading")}</p>;
  const u = unit.data;
  const label = (x: UnitType) => i18n.language.startsWith("ar") && x.arabicName || x.name;
  const tabs = (["details", "memberships", "grants", "history"] as const).filter(key =>
    key === "memberships" ? caps.data?.manageMembers : key === "grants" ? caps.data?.manageGrants : true);
  const unitType = types.data?.find(x => x.id === u.typeId);
  return <div className="space-y-4">
    <Button asChild variant="link"><Link to="/organizations">{t("structure")}</Link></Button>
    <EntityPageHeader icon={FolderTree} title={label(u)} description={u.description || undefined} />
    <nav aria-label={t("details")} className="flex flex-wrap gap-2">{tabs.map(tab =>
      <Button asChild variant={tab === section ? "soft" : "ghost"} key={tab}><Link aria-current={tab === section ? "page" : undefined}
        to={`/organizations/units/${id}${tab === "details" ? "" : "/"+tab}`}>{t(tab)}</Link></Button>)}</nav>
    {caps.error && <ErrorBand message={describe(caps.error)} />}
    {section === "details" ? <EntityListCard className="space-y-4 p-5">
      <dl className="grid grid-cols-2 gap-4 sm:grid-cols-3">{([
        ["code", u.code], ["type", unitType && label(unitType)], ["status", t(u.isActive ? "active" : "inactive")],
        ["sort", u.sortOrder], ["arabicName", u.arabicName], ["name", u.name],
      ] as const).map(([key, value]) => <div key={key}><dt className="text-sm text-muted-foreground">{t(key)}</dt><dd>{value ?? "—"}</dd></div>)}</dl>
      {caps.data?.manageHierarchy && <div className="flex flex-wrap gap-2">
        <Button variant="outline" onClick={() => setEditor({ mode: "unit", unit: u })}>{t("edit")}</Button>
        {u.isActive && <Button variant="outline" onClick={() => setEditor({ mode: "unit", parentId: id })}>{t("newChild")}</Button>}
        {caps.data.manageRoots && <Button variant="outline" onClick={() => setEditor({ mode: "move", unit: u })}>{t("move")}</Button>}
        <Button variant="outline" disabled={write.isPending} onClick={() => write.mutate({ path: `units/${id}/activity`, method: "PUT",
          body: { id, isActive: !u.isActive } })}>{t(u.isActive ? "deactivate" : "activate")}</Button>
      </div>}
    </EntityListCard> : section === "history" ? (history.error ? <ErrorBand message={describe(history.error)} /> :
      <EntityListCard className="divide-y p-4">{history.data?.map(row => <div key={row.id} className="flex flex-wrap justify-between gap-2 py-3">
        <div><strong>{t(row.action)}</strong>{row.createdBy && <p className="text-sm text-muted-foreground">{t("by")} · <bdi>{row.createdBy}</bdi></p>}</div>
        <time dateTime={row.createdOnUtc}>{formatDateTimeMono(row.createdOnUtc)}</time></div>)}
        {!history.data?.length && t(history.isPending ? "loading" : "empty")}</EntityListCard>) :
      caps.isPending ? <p>{t("loading")}</p> :
      (section === "memberships" && caps.data?.manageMembers || section === "grants" && caps.data?.manageGrants) ?
        <Assignments key={section} id={id} grants={section === "grants"} active={u.isActive} /> : <ErrorBand message={t("forbidden")} />}
    {editor && <UnitEditor editor={editor} types={types.data ?? []} tree={tree.data ?? []} close={() => setEditor(null)} />}
  </div>;
}

export function OrganizationsPage() {
  const { unitId, section } = useParams();
  const { pathname } = useLocation();
  const { user, permissionsHydrated } = useAuth();
  const { t } = useTranslation("organizations");
  if (!permissionsHydrated) return <p>{t("loading")}</p>;
  if (!user?.permissions.includes("Permissions.Organizations.View")) return <ErrorBand message={t("forbidden")} />;
  return unitId ? <Details key={unitId} id={unitId} section={section ?? "details"} /> :
    <Structure key={pathname} typesOnly={pathname.endsWith("/types")} />;
}
