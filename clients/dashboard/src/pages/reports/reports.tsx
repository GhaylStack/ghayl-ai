import { useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { FileText } from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "@/auth/use-auth";
import { exportReport, listReports, listUnits, preview, type Definition, type Parameters, type ReportFormat } from "@/api/reports";
import { Combobox, EntityListCard, EntityPageHeader, EntityPager, EntitySearch, ErrorBand, Field } from "@/components/list";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { describe, formatNumber } from "@/lib/list-helpers";

const statuses = ["Open","InProgress","Resolved","Closed"] as const;
const priorities = ["Low","Medium","High","Critical"] as const;

function showFile(blob: Blob, id: string, format: ReportFormat) {
  const url = URL.createObjectURL(blob);
  if (format === "print") {
    const frame = document.createElement("iframe");
    frame.hidden = true;
    frame.setAttribute("sandbox", "allow-same-origin allow-modals");
    const dispose = () => { frame.remove(); URL.revokeObjectURL(url); };
    frame.onload = () => {
      const win = frame.contentWindow;
      if (!win) { dispose(); return; }
      win.addEventListener("afterprint", dispose, { once:true });
      void win.document.fonts.ready.then(() => win.print());
    };
    frame.src = url;
    document.body.append(frame);
    window.setTimeout(dispose, 300000);
    return;
  }
  const link = document.createElement("a");
  link.href=url;
  link.download=id+"."+format;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(url), 30000);
}

export function ReportsPage() {
  const { t, i18n } = useTranslation("reports");
  const { user } = useAuth();
  const [term, setTerm] = useState("");
  const [selected, setSelected] = useState("");
  const query = useQuery({ queryKey:["reports","definitions",user?.id,user?.tenant,i18n.language], queryFn:listReports });
  const available = (query.data ?? []).filter(r => (r.name+" "+r.description).toLocaleLowerCase().includes(term.trim().toLocaleLowerCase()));
  const report = available.find(r => r.id === selected);
  return <div className="space-y-5">
    <EntityPageHeader icon={FileText} title={t("title")} />
    <EntitySearch value={term} onChange={setTerm} placeholder={t("search")} />
    {query.error && <ErrorBand message={describe(query.error)} />}
    {query.isPending && <p role="status">{t("loading")}</p>}
    {query.isSuccess && !available.length && <p>{t("emptyCatalog")}</p>}
    <div className="grid gap-3 md:grid-cols-3">{available.map(item => <EntityListCard key={item.id} className="p-4">
      <Button variant={item.id === selected ? "secondary" : "ghost"} aria-pressed={item.id === selected} onClick={() => setSelected(item.id)}>{item.name}</Button>
      <p className="mt-2 text-sm text-muted-foreground">{item.description}</p>
    </EntityListCard>)}</div>
    {report && <ReportPanel key={report.id + i18n.language} report={report} />}
  </div>;
}

function ReportPanel({ report }: { report: Definition }) {
  const { t, i18n } = useTranslation("reports");
  const { user } = useAuth();
  const [filters, setFilters] = useState<Parameters>({});
  const [applied, setApplied] = useState<Parameters>({});
  const [page,setPage] = useState(1);
  const size=Math.min(25,report.maxPreviewSize);
  const query = useQuery({queryKey:["reports",report.id,user?.id,user?.tenant,i18n.language,applied,page],
    queryFn:({signal})=>preview(report.id,{...applied,page,pageSize:size},signal), retry:false});
  const units = useQuery({queryKey:["reports",report.id,"units",user?.id,user?.tenant,i18n.language], queryFn:()=>listUnits(report.id),enabled:report.filters.includes("unitId")});
  const download=useMutation({mutationFn:exportReport,onSuccess:(blob,input)=>showFile(blob,input.id,input.format),
    onError:(e)=>toast.error(describe(e))});
  const changed = (key: keyof Parameters, value: string | null) => setFilters(old => ({...old,[key]:value || undefined}));
  const lookup = (key: string) => t(key as keyof typeof import("@/locales/en-US/reports.json"), {defaultValue:key});
  const count=query.data?.totalCount ?? 0;
  const dirty = JSON.stringify(filters) !== JSON.stringify(applied);
  const canExport=user?.permissions.includes("Permissions.Reporting.Export");
  return <section className="space-y-4">
    <EntityListCard className="space-y-4 p-4"><h2 className="font-semibold">{report.name}</h2>
      <form className="flex flex-wrap items-end gap-3" onSubmit={e=>{e.preventDefault();setPage(1);setApplied({...filters});void (!dirty && query.refetch());}}>
        {(["from","to"] as const).filter(key=>report.filters.includes(key)).map(key=><Field key={key} id={"report-"+key} label={t(key)}>
          <Input type="date" id={"report-"+key} value={filters[key] ?? ""} onChange={e=>changed(key,e.target.value)} /></Field>)}
        {report.filters.includes("status") && <Combobox label={t("status")} value={filters.status ?? null} onChange={v=>changed("status",v)}
          options={[{value:"",label:t("all")},...(report.id==="directory"?["Active","Inactive"]:statuses).map(value=>({value,label:lookup(value)}))]} />}
        {report.filters.includes("priority") && <Combobox label={t("priority")} value={filters.priority ?? null} onChange={v=>changed("priority",v)}
          options={[{value:"",label:t("all")},...priorities.map(value=>({value,label:t(value)}))]} />}
        {report.filters.includes("unitId") && <Combobox label={t("unitId")} value={filters.unitId ?? null} onChange={v=>changed("unitId",v)}
          options={[{value:"",label:t("all")},...(units.data ?? []).map(u=>({value:u.id,label:u.name}))]} />}
        <Button type="submit">{t("preview")}</Button>
      </form>{units.error && <ErrorBand message={describe(units.error)} />}
    </EntityListCard>
    {query.error && <ErrorBand message={describe(query.error)} />}
    {query.isPending && <p role="status">{t("loading")}</p>}
    {query.data && <EntityListCard className="space-y-4 p-4">
      <div className="flex flex-wrap items-center justify-between gap-3"><p>{t("rows")} · {formatNumber(count)}</p>
        {canExport && <div className="flex flex-wrap gap-2">{report.formats.map(format=><Button key={format} variant="outline" disabled={download.isPending || dirty}
          onClick={()=>download.mutate({id:report.id,format,parameters:applied})}>{t(format)}</Button>)}</div>}</div>
      {query.data.rows.length ? <div className="overflow-x-auto"><table className="w-full text-start text-sm"><thead><tr>
        {report.columns.map(c=><th scope="col" className="border-b p-2 text-start" key={c.key}>{c.label}</th>)}</tr></thead><tbody>
        {query.data.rows.map((row,index)=><tr key={index}>{row.map((v,i)=>{
          let text=String(v ?? "—");
          if(typeof v==="boolean") text=t(v?"yes":"no");
          if(typeof v==="number") text=report.columns[i].key==="year" ? String(v) : formatNumber(v);
          if(typeof v==="string" && report.columns[i].type==="date") text=new Intl.DateTimeFormat(i18n.language,{dateStyle:"short",timeStyle:"short",timeZone:"UTC"}).format(new Date(v));
          if(typeof v==="string" && report.columns[i].type==="enum") text=lookup(v);
          return <td key={report.columns[i].key} className="border-b p-2"><bdi>{text}</bdi></td>;
        })}</tr>)}</tbody></table></div> : <p>{t("empty")}</p>}
      {query.data.totals.map(total=><p key={total.label}>{t("total")} · <bdi>{total.label} {formatNumber(total.value)}</bdi></p>)}
      <EntityPager page={page} totalPages={Math.max(1,Math.ceil(count/size))} hasPrev={page>1} hasNext={page*size<count}
        onPrev={()=>setPage(p=>p-1)} onNext={()=>setPage(p=>p+1)} />
    </EntityListCard>}
  </section>;
}
