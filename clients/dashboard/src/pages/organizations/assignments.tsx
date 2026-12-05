import { useState, type FormEvent } from "react";
import { UserPicker } from "@/components/identity/user-picker";
import { useTranslation } from "react-i18next";
import type { Assignment } from "@/api/organizations";
import { useAuth } from "@/auth/use-auth";
import { Combobox, EntityListCard, ErrorBand, Field } from "@/components/list";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { describe, formatDate } from "@/lib/list-helpers";
import { useOrganizationWrite, useOrganizations } from "./hooks";

const scopeChoices = [
  ["Permissions.Organizations.View", "view"],
  ["Permissions.Organizations.ManageHierarchy", "hierarchy"],
  ["Permissions.Organizations.ManageMembers", "members"],
  ["Permissions.Workflows.ManageDefinitions", "scopeManageDefinitions"],
  ["Permissions.Workflows.Request", "scopeRequest"],
  ["Permissions.Workflows.Approve", "scopeApprove"],
  ["Permissions.Tickets.View", "scopeTicketView"],
  ["Permissions.Tickets.Respond", "scopeTicketRespond"],
  ["Permissions.Workflows.Delegate", "scopeDelegate"],
] as const;

function AssignmentForm({ id, grants, close }: { id: string; grants: boolean; close: () => void }) {
  const { t } = useTranslation("organizations");
  const { user } = useAuth();
  const [activeSelection, setActiveSelection] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const [permission, setPermission] = useState<string | null>(scopeChoices[0][0]);
  const eligible = !!selected && activeSelection && (!grants || selected !== user?.id);
  const write = useOrganizationWrite();
  function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!eligible) return;
    const values = new FormData(event.currentTarget);
    const from = String(values.get("from") || "");
    const until = String(values.get("until") || "");
    write.mutate({ path: `units/${id}/${grants ? "grants" : "memberships"}`,
      body: { id, userId: selected, validFromUtc: new Date(from).toISOString(),
        validUntilUtc: until ? new Date(until).toISOString() : null,
        ...(grants ? { permission, includeDescendants: values.has("include") } : { isPrimary: values.has("include") }) } },
      { onSuccess: close });
  }
  return <EntityListCard className="p-4"><form className="grid gap-4" onSubmit={save}>
    <UserPicker value={selected} placeholder={t("findUser")} onChange={(next, profile) => {
      setSelected(next);
      setActiveSelection(profile?.isActive ?? false);
    }} />
    {selected && !eligible && <ErrorBand message={t("ineligible")} />}
    {grants && <Combobox label={t("permission")} value={permission} onChange={setPermission}
      options={scopeChoices.filter(([value]) => user?.permissions.includes(value)).map(([value, key]) => ({ value, label: t(key) }))} />}
    <div className="grid gap-3 sm:grid-cols-2">
      <Field id="org-from" label={t("start")} required><Input id="org-from" name="from" type="datetime-local" required /></Field>
      <Field id="org-until" label={t("until")}><Input id="org-until" name="until" type="datetime-local" /></Field>
    </div>
    <label className="flex items-center gap-2"><input name="include" type="checkbox" />{t(grants ? "descendants" : "primary")}</label>
    <div className="flex gap-2"><Button disabled={write.isPending || !eligible} type="submit">{t("save")}</Button>
      <Button variant="outline" type="button" onClick={close}>{t("cancel")}</Button></div>
  </form></EntityListCard>;
}

export function Assignments({ id, grants, active }: { id: string; grants: boolean; active: boolean }) {
  const { t } = useTranslation("organizations");
  const [adding, setAdding] = useState(false);
  const path = `units/${id}/${grants ? "grants" : "memberships"}`;
  const rows = useOrganizations<Assignment[]>(path);
  const write = useOrganizationWrite();
  return <section className="space-y-3">
    {active && !adding && <Button onClick={() => setAdding(true)}>{t(grants ? "grant" : "assign")}</Button>}
    {adding && <AssignmentForm id={id} grants={grants} close={() => setAdding(false)} />}
    {rows.error ? <ErrorBand message={describe(rows.error)} /> : <EntityListCard className="divide-y p-4">
      {rows.data?.map(row => {
        const ended = row.endedOnUtc || row.revokedOnUtc;
        const label = scopeChoices.find(([value]) => value === row.permission)?.[1];
        return <div key={row.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
          <div><p className="font-semibold">{grants && label ? t(label) : t(row.isPrimary ? "primary" : "additional")}</p>
            <p dir="ltr" className="text-start text-sm text-muted-foreground">{row.userId}</p>
            <p className="text-sm">{formatDate(row.validFromUtc)} – {ended || row.validUntilUtc ? formatDate(ended || row.validUntilUtc) : t("noEnd")}</p>
            {grants && <p className="text-sm">{t(row.includeDescendants ? "descendants" : "direct")}</p>}
          </div>
          {ended ? <span>{t(grants ? "revoked" : "ended")}</span> :
            <Button variant="outline" disabled={write.isPending} onClick={() => write.mutate({
              path: `${path}/${row.id}/${grants ? "revoke" : "end"}` })}>{t(grants ? "revoke" : "end")}</Button>}
        </div>;
      })}
      {!rows.data?.length && <p>{t(rows.isPending ? "loading" : "empty")}</p>}
    </EntityListCard>}
  </section>;
}
