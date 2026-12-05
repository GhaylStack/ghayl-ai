import { useId, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { listRoles } from "@/api/identity";
import type { Definition, Step } from "@/api/workflows";
import { useWorkflow } from "./hooks";
import { UserPicker } from "@/components/identity/user-picker";
import { EntityListCard, ErrorBand, Field } from "@/components/list";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { describe } from "@/lib/list-helpers";
import { useWorkflowWrite } from "./hooks";

const selectStyle = "w-full rounded-md border border-input bg-background px-3 py-2 text-sm";
export function Choice({ label, value, options, change }: { label: string; value: string; options: { id: string; name: string }[]; change: (id: string) => void }) {
  const { t } = useTranslation("workflows");
  const id = useId();
  return <Field id={id} label={label}><select id={id} className={selectStyle} required value={value} onChange={e => change(e.target.value)}>
    <option value="">{t("select")}</option>{options.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}</select></Field>;
}
function UnitChoice({ value, change, permission = "ManageDefinitions" }: { value: string; change: (id: string) => void; permission?: "Delegate" | "ManageDefinitions" }) {
  const { t, i18n } = useTranslation("workflows");
  const units = useWorkflow<{ id: string; name: string; arabicName?: string }[]>("units?permission=Permissions.Workflows."+permission);
  return <><Choice label={t("unit")} value={value} change={change} options={(units.data ?? [])
    .map(u => ({ id: u.id, name: i18n.language.startsWith("ar") && u.arabicName || u.name }))} />
    {units.error && <ErrorBand message={describe(units.error)} />}</>;
}
function Target({ step, update }: { step: Step; update: (s: Step) => void }) {
  const { t } = useTranslation("workflows");
  const roles = useQuery({ queryKey: ["workflow-role-options"], queryFn: listRoles, enabled: step.assigneeKind === "Role" });
  const change = (id: string) => update({ ...step, targetId: id });
  if (step.assigneeKind === "User") return <UserPicker value={step.targetId || null} onChange={v => change(v ?? "")} />;
  if (step.assigneeKind === "Unit") return <UnitChoice value={step.targetId} change={change} />;
  return <><Choice label={t("Role")} options={roles.data ?? []} value={step.targetId} change={change} />{roles.error && <ErrorBand message={describe(roles.error)} />}</>;
}
const blank = (): Step => ({ name: "", assigneeKind: "User", targetId: "" });
export function PathEditor({ initial, close }: { initial?: Definition; close: () => void }) {
  const { t } = useTranslation("workflows");
  const [steps, setSteps] = useState(() => initial?.steps ?? [blank()]);
  const [unit, setUnit] = useState(initial?.unitId ?? "");
  const write = useWorkflowWrite();
  return <EntityListCard className="p-4"><form className="space-y-4" onSubmit={e => {
    e.preventDefault(); const form = new FormData(e.currentTarget);
    write.mutate({ path: "definitions", body: { name: form.get("name"), familyId: initial?.familyId ?? null,
      unitId: unit, preventSelfApproval: form.has("self"), steps } }, { onSuccess: close });
  }}>
    <Field id="workflow-path-name" label={t("name")}><Input id="workflow-path-name" name="name" required maxLength={160} defaultValue={initial?.name} /></Field>
    {!initial && <UnitChoice value={unit} change={setUnit} />}
    <label className="flex items-center gap-2"><input type="checkbox" name="self" defaultChecked={initial?.preventSelfApproval ?? true} />{t("self")}</label>
    {steps.map((step, index) => {
      const update = (s: Step) => setSteps(ss => ss.map((old, i) => i === index ? s : old));
      return <fieldset key={index} className="space-y-2 rounded-md border p-3"><legend>{t("step")} {index+1}</legend>
        <Field id={`workflow-step-name-${index}`} label={t("stepName")}><Input id={`workflow-step-name-${index}`} required value={step.name} onChange={e => update({ ...step, name: e.target.value })} /></Field>
        <Choice label={t("assignee")} value={step.assigneeKind} options={(["User","Role","Unit"] as const).map(id => ({ id, name: t(id) }))}
          change={k => update({ ...step, assigneeKind: k as Step["assigneeKind"], targetId: "" })} />
        <Target step={step} update={update} />
        {steps.length > 1 && <Button type="button" variant="outline" onClick={() => setSteps(ss => ss.filter((_, i) => i !== index))}>{t("remove")}</Button>}
      </fieldset>;
    })}
    <Button type="button" variant="outline" onClick={() => setSteps(ss => [...ss, blank()])}>{t("addStep")}</Button>
    {write.error && <ErrorBand message={describe(write.error)} />}
    <div className="flex gap-2"><Button disabled={write.isPending || steps.some(s => !s.targetId)}>{t("save")}</Button><Button type="button" variant="ghost" onClick={close}>{t("close")}</Button></div>
  </form></EntityListCard>;
}
export function GrantForm({ close }: { close: () => void }) {
  const { t } = useTranslation("workflows");
  const [unit, setUnit] = useState("");
  const [delegate, setDelegate] = useState<string | null>(null);
  const write = useWorkflowWrite();
  return <EntityListCard className="p-4"><form className="space-y-3" onSubmit={e => {
    e.preventDefault(); const f = new FormData(e.currentTarget);
    const date = (key: string) => new Date(String(f.get(key))).toISOString();
    write.mutate({ path: "delegations", body: { unitId: unit, delegateId: delegate, permission: "Permissions.Workflows.Approve",
      startsAt: date("start"), endsAt: date("end") } }, { onSuccess: close });
  }}><UnitChoice value={unit} change={setUnit} permission="Delegate" /><UserPicker value={delegate} onChange={setDelegate} placeholder={t("delegate")} />
    {(["start","end"] as const).map(key => <Field key={key} id={`workflow-delegation-${key}`} label={t(key)}><Input id={`workflow-delegation-${key}`} type="datetime-local" name={key} required /></Field>)}
    {write.error && <ErrorBand message={describe(write.error)} />}
    <Button disabled={!delegate || write.isPending}>{t("grant")}</Button> <Button type="button" variant="ghost" onClick={close}>{t("close")}</Button>
  </form></EntityListCard>;
}
