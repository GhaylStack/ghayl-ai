import { useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { getSlaHistory, getSlaMetrics, getSlaPolicies, getSlaUnits, saveSlaPolicy, TICKET_PRIORITIES,
  type PolicyInput, type SlaPolicy, type TicketDto } from "@/api/tickets";
import { useAuth } from "@/auth/use-auth";
import { UserPicker } from "@/components/identity/user-picker";
import { Combobox, EntityListCard, ErrorBand, Field } from "@/components/list";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { describe, formatDateTimeMono, formatNumber } from "@/lib/list-helpers";
import { PRIORITY_LABEL_KEY } from "@/lib/ticket-enums";

const metrics = ["covered", "uncovered", "responsesMet", "responsesBreached", "resolutionsMet", "resolutionsBreached", "escalated", "awaitingRecipient"] as const;

export function SlaMetricsPanel() {
  const { t } = useTranslation("tickets");
  const [open, setOpen] = useState(false);
  const query = useQuery({ queryKey: ["tickets", "sla", "metrics"], queryFn: getSlaMetrics, enabled: open });
  return <section className="space-y-3">
    <Button variant="outline" aria-expanded={open} onClick={() => setOpen(!open)}>{t("sla.metrics")}</Button>
    {open && <EntityListCard className="space-y-3 p-4">
      {query.error ? <ErrorBand message={describe(query.error)} /> : query.data ? <>
        <dl className="grid grid-cols-2 gap-4 md:grid-cols-4">{metrics.map(key => <div key={key}>
          <dt className="text-sm text-muted-foreground">{t(`sla.${key}` as const)}</dt><dd className="font-semibold">{formatNumber(query.data[key])}</dd>
        </div>)}</dl>
        <p className="text-sm text-muted-foreground">{t("sla.calculation")}</p>
        <p className="text-sm">{t("sla.asOf")} {formatDateTimeMono(query.data.asOfUtc)}</p>
      </> : t("sla.loading")}
    </EntityListCard>}
  </section>;
}

export function TicketSlaDetail({ ticket }: { ticket: TicketDto }) {
  const { t } = useTranslation("tickets");
  const history = useQuery({ queryKey: ["tickets", "sla", "history", ticket.id], queryFn: () => getSlaHistory(ticket.id), enabled: !!ticket.sla });
  return <EntityListCard className="space-y-3 p-4">
    <h2 className="font-semibold">{t("sla.service")}</h2>
    {ticket.sla ? <>
      <p className="text-sm">{ticket.category} · {t("sla.version")} {formatNumber(ticket.sla.version)}</p>
      <div className="grid gap-3 sm:grid-cols-2">{ticket.sla.targets.map(target => <div className="space-y-1 rounded-lg border p-3 text-sm" key={target.kind}>
        <h3 className="font-semibold">{t(`sla.${target.kind}` as const)} · {t(`sla.${target.status}` as const)}</h3>
        <p>{t("sla.due")} {formatDateTimeMono(target.dueAtUtc)}</p>
        <p>{t("sla.actual")} {formatDateTimeMono(target.actualAtUtc)}</p>
        {target.escalation !== "None" && <p>{t(`sla.${target.escalation}` as const)}</p>}
      </div>)}</div>
      <h3 className="font-semibold">{t("sla.history")}</h3>
      {history.error ? <ErrorBand message={describe(history.error)} /> : <ol className="space-y-2">{history.data?.map((entry, i) =>
        <li className="text-sm" key={i}><time dateTime={entry.atUtc}>{formatDateTimeMono(entry.atUtc)}</time> · {t(`sla.${entry.action}` as const)}
          {entry.target && <> · {t(`sla.${entry.target}` as const)}</>}
          {entry.actorId && <> · {t("sla.actor")} <bdi>{entry.actorId}</bdi></>}
          {entry.recipientId && <> · {t("sla.recipient")} <bdi>{entry.recipientId}</bdi></>}
        </li>)}</ol>}
    </> : <p className="text-sm text-muted-foreground">{t("sla.noPolicy")}</p>}
  </EntityListCard>;
}

export function PolicyManager() {
  const { user } = useAuth();
  const { t } = useTranslation("tickets");
  const [open, setOpen] = useState(false);
  const permitted = !!user?.permissions.includes("Permissions.Tickets.ManageSla");
  const policies = useQuery({ queryKey: ["tickets", "sla", "policies"], queryFn: getSlaPolicies, enabled: open && permitted });
  const [editing, setEditing] = useState<SlaPolicy | "new" | null>(null);
  if (!permitted) return null;
  return <section className="space-y-3">
    <Button variant="outline" aria-expanded={open} onClick={() => setOpen(!open)}>{t("sla.policies")}</Button>
    {open && <EntityListCard className="space-y-3 p-4">
      <Button onClick={() => setEditing("new")}>{t("sla.newPolicy")}</Button>
      {editing && <PolicyForm key={editing === "new" ? "new" : editing.id} policy={editing === "new" ? undefined : editing} close={() => setEditing(null)} />}
      {policies.error && <ErrorBand message={describe(policies.error)} />}
      {policies.data?.length === 0 && <p>{t("sla.empty")}</p>}
      {policies.data?.map(policy => <div className="flex flex-wrap items-center justify-between gap-2 border-t py-2 text-sm" key={policy.id}>
        <div><p className="font-semibold">{policy.name} · {t("sla.version")} {formatNumber(policy.version)}</p>
          <p>{policy.category} · {t(PRIORITY_LABEL_KEY[policy.priority])} · {t(policy.active ? "sla.active" : "sla.inactive")}</p>
          <p>{t("sla.responseMinutes")} {formatNumber(policy.firstResponseMinutes)} · {t("sla.resolutionMinutes")} {formatNumber(policy.resolutionMinutes)}</p>
          <p>{formatDateTimeMono(policy.changedAtUtc)} · <bdi>{policy.changedBy}</bdi></p>
        </div>
        {policy.current && <Button variant="outline" onClick={() => setEditing(policy)}>{t("sla.revise")}</Button>}
      </div>)}
    </EntityListCard>}
  </section>;
}

function PolicyForm({ policy, close }: { policy?: SlaPolicy; close: () => void }) {
  const { t, i18n } = useTranslation("tickets");
  const cache = useQueryClient();
  const [unitId, setUnitId] = useState(policy?.unitId ?? "");
  const [fallback, setFallback] = useState<string | null>(policy?.fallbackUserId ?? null);
  const [priority, setPriority] = useState<PolicyInput["priority"]>(policy?.priority ?? "Medium");
  const units = useQuery({ queryKey: ["tickets", "sla", "units"], queryFn: getSlaUnits });
  const save = useMutation({ mutationFn: saveSlaPolicy, onSuccess: () => {
    void cache.invalidateQueries({ queryKey: ["tickets"] }); close();
  } });
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    save.mutate({ name: String(values.get("name")).trim(), category: String(values.get("category")).trim(), priority, unitId,
      expectedVersion: policy?.version ?? 0, active: values.has("active"), escalate: values.has("escalate"), fallbackUserId: fallback,
      firstResponseMinutes: Number(values.get("firstResponseMinutes")), resolutionMinutes: Number(values.get("resolutionMinutes")) });
  }
  return <form className="grid gap-3 border-t py-3" onSubmit={submit}>
    <Field id="sla-name" label={t("sla.name")}><Input id="sla-name" name="name" maxLength={160} defaultValue={policy?.name} required /></Field>
    <Field id="sla-category" label={t("sla.category")}><Input id="sla-category" name="category" maxLength={80} readOnly={!!policy} defaultValue={policy?.category} required /></Field>
    {policy ? <p>{t(PRIORITY_LABEL_KEY[priority])}</p> :
      <Combobox label={t("create.fieldPriority")} value={priority} onChange={v => { const choice = TICKET_PRIORITIES.find(p => p === v); if (choice) setPriority(choice); }}
        options={TICKET_PRIORITIES.map(value => ({ value, label: t(PRIORITY_LABEL_KEY[value]) }))} />}
    {units.error && <ErrorBand message={describe(units.error)} />}
    <Combobox label={t("sla.unit")} value={unitId} onChange={v => setUnitId(v ?? "")}
      options={(units.data ?? []).map(u => ({ value: u.id, label: (i18n.language.startsWith("ar") && u.arabicName) || u.name }))} />
    <div className="grid gap-3 sm:grid-cols-2">
      {(["firstResponseMinutes", "resolutionMinutes"] as const).map(key => <Field key={key} id={"sla-" + key} label={t(key === "firstResponseMinutes" ? "sla.responseMinutes" : "sla.resolutionMinutes")}>
        <Input id={"sla-" + key} name={key} type="number" min={1} max={525600} defaultValue={policy?.[key]} required />
      </Field>)}
    </div>
    <label className="flex items-center gap-2"><input name="active" type="checkbox" defaultChecked={policy?.active ?? true} />{t("sla.active")}</label>
    <label className="flex items-center gap-2"><input name="escalate" type="checkbox" defaultChecked={policy?.escalate ?? true} />{t("sla.enableEscalation")}</label>
    <div><p className="text-sm">{t("sla.fallback")}</p><UserPicker value={fallback} onChange={setFallback} /></div>
    {save.error && <ErrorBand message={describe(save.error)} />}
    <div className="flex gap-2"><Button type="submit" disabled={save.isPending || !unitId}>{t("sla.saveVersion")}</Button>
      <Button type="button" variant="outline" onClick={close}>{t("create.cancel")}</Button></div>
  </form>;
}
