import { useId, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { ArrowDown, ArrowUp, FolderSync, History, Loader2, Plus, RefreshCw, Route, Trash2 } from "lucide-react";
import { useAuth } from "@/auth/use-auth";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Dialog, DialogContent, DialogHeader, DialogTitle, DialogDescription, DialogBody, DialogFooter } from "@/components/ui/dialog";
import { ApiRequestError } from "@/lib/api-client";
import { getCollections, getDocuments, getDocument, type KnowledgeCollection, type Citation } from "@/api/knowledge";
import { listWorkflows, saveWorkflow, deleteWorkflow, runWorkflow, listWorkflowRuns, readWorkflowRun, cancelWorkflowRun,
  listSources, listConnectors, saveConnector, deleteConnector, syncConnector, listConnectorSyncs,
  type WorkflowStep, type WorkflowInput, type KnowledgeWorkflow, type AutomationTask,
  type Connector, type ConnectorInput, type WorkflowRun } from "@/api/automation";
import { WorkflowDependencies, WorkflowParentLabels } from "./workflow-graph";
import { enableWorkflowGraph, removeWorkflowStep } from "./workflow-graph-model";
import { ReviewRunButton } from "./review-run-button";
import { usePendingRunKeys } from "./pending-run-keys";
import "./automation.css";

const tasks: AutomationTask[] = ["retrieve", "answer", "summarize", "extract"];
type Draft = WorkflowInput & { id?: string };
type ConnectorDraft = ConnectorInput & { id?: string };
type DeleteTarget = { kind: "workflow" | "connector"; id: string };

function useLabels() {
  const { t } = useTranslation("automation");
  const status = (value: string) => {
    const values = { never: t("status.never"), running: t("status.running"), cancelling: t("status.cancelling"), completed: t("status.completed"), refused: t("status.refused"), failed: t("status.failed"), cancelled: t("status.cancelled"), skipped: t("status.skipped"), interrupted: t("status.interrupted") };
    return values[value as keyof typeof values] ?? t("requestFailed");
  };
  const error = (value: unknown) => value instanceof ApiRequestError
    ? value.status === 409 ? t("conflict") : value.status === 400 ? t("invalidRequest") : [403, 404].includes(value.status) ? t("accessDenied") : value.status === 503 ? t("serviceUnavailable") : t("requestFailed")
    : t("requestFailed");
  const reason = (code: string | null) => code === "service_unavailable" ? t("serviceUnavailable")
    : ["access_denied", "source_unavailable", "access_changed"].includes(code ?? "") ? t("accessDenied")
    : ["no_evidence", "unsupported_answer"].includes(code ?? "") ? t("noEvidence")
    : code === "automation_cancelled" ? t("cancelledHint")
    : code === "condition_not_met" ? t("conditionNotMet")
    : code === "dependency_unavailable" ? t("dependencyUnavailable")
    : t("requestFailed");
  return { t, status, error, reason };
}

export function AutomationPage() {
  const { user, permissionsHydrated } = useAuth();
  const { t } = useTranslation("automation");
  if (!permissionsHydrated) return <p className="automation-message">{t("loading")}</p>;
  if (!user?.permissions.some(p => ["Permissions.Automation.Read", "Permissions.Automation.Connectors"].includes(p)))
    return <p className="automation-message" role="status">{t("noAccess")}</p>;
  return <AutomationWorkspace key={`${user.tenant}:${user.id}`} />;
}

function AutomationWorkspace() {
  const fieldId = useId();
  const { user } = useAuth();
  const { t, i18n } = useTranslation("automation");
  const labels = useLabels();
  const client = useQueryClient();
  const root = ["automation", user?.tenant, user?.id] as const;
  const pendingRuns = usePendingRunKeys(user?.tenant, user?.id);
  const can = (permission: string) => user?.permissions.includes(permission) ?? false;
  const canRead = can("Permissions.Automation.Read");
  const canManage = can("Permissions.Automation.Manage");
  const canConnect = can("Permissions.Automation.Connectors");
  const [view, setView] = useState<"workflows" | "connectors">(canRead ? "workflows" : "connectors");
  const [selectedId, setSelectedId] = useState("");
  const [draft, setDraft] = useState<Draft | null>(null);
  const [connectorDraft, setConnectorDraft] = useState<ConnectorDraft | null>(null);
  const [runId, setRunId] = useState("");
  const [connectorId, setConnectorId] = useState("");
  const [source, setSource] = useState<Citation | null>(null);
  const [deleting, setDeleting] = useState<DeleteTarget | null>(null);
  const collections = useQuery({ queryKey: [...root, "collections"], queryFn: ({ signal }) => getCollections(signal), enabled: can("Permissions.Knowledge.Read") });
  const workflows = useQuery({ queryKey: [...root, "workflows"], queryFn: ({ signal }) => listWorkflows(signal), enabled: canRead });
  const connectors = useQuery({ queryKey: [...root, "connectors"], queryFn: ({ signal }) => listConnectors(signal), enabled: canConnect });
  const sources = useQuery({ queryKey: [...root, "sources"], queryFn: ({ signal }) => listSources(signal), enabled: canConnect });
  const run = useQuery({
    queryKey: [...root, "run", runId], queryFn: ({ signal }) => readWorkflowRun(runId, signal), enabled: Boolean(runId), staleTime: 0,
    refetchInterval: ({ state }) => (state.data?.status === "running" || state.data?.status === "cancelling") ? 2500 : false,
  });
  const syncs = useQuery({ queryKey: [...root, "syncs", connectorId], queryFn: ({ signal }) => listConnectorSyncs(connectorId, signal), enabled: Boolean(connectorId) && canConnect });
  const selected = workflows.data?.find(w => w.id === selectedId);
  const graph = draft?.steps.some(step => !!step.nodeId) ?? false;
  const defaultStep = (): WorkflowStep => ({ name: t("stepNumber", { number: 1 }), task: "retrieve", prompt: "", collectionId: collections.data?.[0]?.id ?? "", usePreviousDocument: false, language: i18n.language.startsWith("ar") ? "ar" : "en" });
  const save = useMutation({ mutationFn: (value: Draft) => saveWorkflow(value.id, value), onSuccess: value => { setSelectedId(value.id); setDraft(null); void client.invalidateQueries({ queryKey: [...root, "workflows"] }); } });
  const execute = useMutation({ mutationFn: runWorkflow, retry: false,
    onError: () => {
      void client.invalidateQueries({ queryKey: [...root, "workflows"] });
      void client.invalidateQueries({ queryKey: [...root, "history"] });
    },
    onSuccess: value => { setRunId(value.id); client.setQueryData([...root, "run", value.id], value); void client.invalidateQueries({ queryKey: [...root, "history", value.workflowId] }); } });
  const history = useQuery({
    queryKey: [...root, "history", selectedId], queryFn: ({ signal }) => listWorkflowRuns(selectedId, signal),
    enabled: Boolean(selectedId) && canRead, refetchInterval: execute.isPending ? 2500 : false,
  });
  const cancel = useMutation({ mutationFn: cancelWorkflowRun, retry: false, onSettled: (_data, _error, id) => {
    void client.invalidateQueries({ queryKey: [...root, "history", selectedId] });
    void client.invalidateQueries({ queryKey: [...root, "run", id] });
  } });
  const connectorSave = useMutation({ mutationFn: (value: ConnectorDraft) => saveConnector(value.id, value), onSuccess: value => { setConnectorId(value.id); setConnectorDraft(null); void client.invalidateQueries({ queryKey: [...root, "connectors"] }); } });
  const sync = useMutation({ mutationFn: syncConnector, onSuccess: value => { setConnectorId(value.connectorId); void client.invalidateQueries({ queryKey: [...root, "syncs", value.connectorId] }); void client.invalidateQueries({ queryKey: [...root, "connectors"] }); void client.invalidateQueries({ queryKey: [...root, "collections"] }); void client.invalidateQueries({ queryKey: ["knowledge", user?.tenant, user?.id] }); } });
  const remove = useMutation({ mutationFn: (value: DeleteTarget) => value.kind === "workflow" ? deleteWorkflow(value.id) : deleteConnector(value.id), onSuccess: (_, value) => { setDeleting(null); if (value.kind === "workflow") { setSelectedId(""); setRunId(""); } else setConnectorId(""); void client.invalidateQueries({ queryKey: root }); } });
  const chooseWorkflow = (workflow: KnowledgeWorkflow) => { setSelectedId(workflow.id); setDraft(null); setRunId(""); execute.reset(); cancel.reset(); save.reset(); };
  const chooseRun = (value: WorkflowRun) => { setRunId(value.id); void client.invalidateQueries({ queryKey: [...root, "run", value.id] }); };
  const mutationError = [save.error, execute.error, cancel.error, connectorSave.error, sync.error, remove.error].find(Boolean);

  return <main className="automation-page">
    <header className="automation-heading"><div className="automation-mark"><Route aria-hidden="true" /></div><div><h1>{t("title")}</h1><p>{t("subtitle")}</p></div></header>
    <nav className="automation-tabs" aria-label={t("title")}>
      {canRead && <Button variant={view === "workflows" ? "default" : "ghost"} onClick={() => setView("workflows")}>{t("workflows")}</Button>}
      {canConnect && <Button variant={view === "connectors" ? "default" : "ghost"} onClick={() => setView("connectors")}><FolderSync />{t("connectors")}</Button>}
    </nav>
    {mutationError && <p className="automation-error" role="alert">{mutationError === execute.error && !(execute.error instanceof ApiRequestError && [400, 403, 404, 409].includes(execute.error.status)) ? t("runUncertain") : labels.error(mutationError)}</p>}
    {collections.isError && <p className="automation-error" role="alert">{labels.error(collections.error)}</p>}
    {view === "workflows" ? <div className="automation-layout">
      <aside className="automation-panel automation-list">
        <div className="automation-toolbar"><h2>{t("workflows")}</h2>{canManage && <Button size="sm" onClick={() => { save.reset(); setDraft({ name: "", steps: [defaultStep()] }); }}><Plus />{t("newWorkflow")}</Button>}</div>
        {workflows.isLoading ? <p>{t("loading")}</p> : workflows.isError ? <p role="alert">{labels.error(workflows.error)}</p> : workflows.data?.length ? workflows.data.map(workflow => <button type="button" className="automation-item" aria-pressed={selectedId === workflow.id} key={workflow.id} onClick={() => chooseWorkflow(workflow)}><strong>{workflow.name}</strong><small>{t("stepCount", { count: workflow.steps.length })} · {t("version", { number: workflow.revision })}</small></button>) : <div className="automation-empty"><Route /><h3>{t("emptyWorkflows")}</h3><p>{t("emptyWorkflowsDescription")}</p></div>}
      </aside>
      <section className="automation-panel automation-detail">
        {draft ? <form onSubmit={(event: FormEvent) => { event.preventDefault(); save.mutate(draft); }}>
          <div className="automation-field"><label htmlFor={`${fieldId}-workflow-name`}>{t("workflowName")}</label><Input id={`${fieldId}-workflow-name`} required maxLength={160} value={draft.name} onChange={e => setDraft({ ...draft, name: e.target.value })} /></div>
          {!graph && <Button type="button" variant="outline" onClick={() => setDraft({ ...draft, steps: enableWorkflowGraph(draft.steps) })}>{t("enableDependencies")}</Button>}
          <div className="automation-steps">{draft.steps.map((step, index) => <StepEditor key={step.nodeId ?? index} index={index} steps={draft.steps} step={step} collections={collections.data ?? []} queryRoot={root}
            change={next => setDraft({ ...draft, steps: draft.steps.map((value, n) => n === index ? next : value) })}
            remove={() => setDraft({ ...draft, steps: removeWorkflowStep(draft.steps, index) })}
            move={direction => { const steps = [...draft.steps]; [steps[index], steps[index + direction]] = [steps[index + direction], steps[index]]; steps[0] = { ...steps[0], usePreviousDocument: false }; setDraft({ ...draft, steps }); }} />)}</div>
          <div className="automation-toolbar"><Button type="button" variant="outline" disabled={draft.steps.length >= 8} onClick={() => setDraft({ ...draft, steps: [...draft.steps, { ...defaultStep(), name: t("stepNumber", { number: draft.steps.length + 1 }),
            nodeId: graph ? crypto.randomUUID() : undefined }] })}><Plus />{t("addStep")}</Button><div><Button type="button" variant="ghost" onClick={() => setDraft(null)}>{t("cancel")}</Button><Button type="submit" disabled={save.isPending || !collections.data?.length}>{save.isPending && <Loader2 className="animate-spin" />}{t("save")}</Button></div></div>
        </form> : selected ? <>
          <div className="automation-toolbar"><div><h2>{selected.name}</h2><small>{t("version", { number: selected.revision })}</small></div><div className="automation-actions">{canManage && <><Button variant="outline" onClick={() => { save.reset(); setDraft({ ...selected, steps: selected.steps.map(s => ({ ...s })) }); }}>{t("edit")}</Button><Button variant="ghost" aria-label={t("delete")} onClick={() => setDeleting({ kind: "workflow", id: selected.id })}><Trash2 /></Button></>}<ReviewRunButton key={`${user?.tenant}:${user?.id}:${selected.id}:${selected.revision}`} workflow={selected} queryRoot={root} collections={collections.data ?? []}
            disabled={execute.isPending || !can("Permissions.Automation.Execute")} pendingRuns={pendingRuns} confirm={execute.mutateAsync}
            refresh={() => { void workflows.refetch(); }} /></div></div>
          <ol className="automation-sequence">{selected.steps.map((step, index) => <li key={step.nodeId ?? index}><span>{index + 1}</span><div><strong>{step.name}</strong><small>{t(step.task)} · {step.prompt}</small><WorkflowParentLabels step={step} steps={selected.steps} /></div></li>)}</ol>
          {execute.isPending && <p className="automation-notice" role="status"><Loader2 className="animate-spin" />{t("runningHint")}</p>}
          <div className="automation-toolbar"><h3><History />{t("history")}</h3><Button size="sm" variant="ghost" onClick={() => { void history.refetch(); if (runId) void run.refetch(); }}><RefreshCw />{t("refresh")}</Button></div>
          {history.isError ? <p role="alert">{labels.error(history.error)}</p> : history.data?.length ? <div className="automation-history">{history.data.map(value => <button type="button" key={value.id} onClick={() => chooseRun(value)} aria-pressed={runId === value.id}><span>{new Date(value.startedOnUtc).toLocaleString(i18n.language)}</span><span className="automation-status" data-status={value.status}>{labels.status(value.status)}</span>
            {value.requiresReconciliation && <strong>{t("reviewNeeded")}</strong>}
          </button>)}</div> : <p>{t("noRuns")}</p>}
          {runId && (run.isPending ? <p role="status">{t("loading")}</p> : run.isError ? <p className="automation-error" role="alert">{labels.error(run.error)}</p> : run.data ? <>
            {run.data.status === "running" && can("Permissions.Automation.Execute") &&
              <Button variant="outline" disabled={cancel.isPending} onClick={() => cancel.mutate(runId)}>{t("requestRunCancellation")}</Button>}
            {run.data.status === "cancelling" && <p role="status">{t("runCancellingHint")}</p>}
            <RunResults run={run.data} openSource={setSource} />
          </> : null)}
        </> : <div className="automation-empty"><Route /><p>{t("emptyWorkflowsDescription")}</p></div>}
      </section>
    </div> : <div className="automation-layout">
      <aside className="automation-panel automation-list"><div className="automation-toolbar"><h2>{t("connectors")}</h2><Button size="sm" disabled={!sources.data?.length || !collections.data?.some(c => c.canManage)} onClick={() => { connectorSave.reset(); setConnectorDraft({ name: "", sourceId: sources.data?.[0]?.id ?? "", collectionId: collections.data?.find(c => c.canManage)?.id ?? "" }); }}><Plus />{t("newConnector")}</Button></div>
        {sources.isError ? <p role="alert">{labels.error(sources.error)}</p> : !sources.isLoading && !sources.data?.length && <p className="automation-notice">{t("emptySources")}</p>}
        {connectors.isError ? <p role="alert">{labels.error(connectors.error)}</p> : connectors.isLoading ? <p>{t("loading")}</p> : connectors.data?.length ? connectors.data.map(connector => <button type="button" className="automation-item" key={connector.id} aria-pressed={connectorId === connector.id} onClick={() => { setConnectorId(connector.id); setConnectorDraft(null); }}><strong>{connector.name}</strong><small>{labels.status(connector.lastStatus)}</small></button>) : <p>{t("emptyConnectors")}</p>}
        <p className="automation-muted">{t("sourceHelp")}</p>
      </aside>
      <section className="automation-panel automation-detail">
        {connectorDraft ? <form onSubmit={event => { event.preventDefault(); connectorSave.mutate(connectorDraft); }} className="automation-form">
          <div className="automation-field"><label htmlFor={`${fieldId}-connector-name`}>{t("connectorName")}</label><Input id={`${fieldId}-connector-name`} required maxLength={160} value={connectorDraft.name} onChange={e => setConnectorDraft({ ...connectorDraft, name: e.target.value })} /></div>
          <div className="automation-field"><label htmlFor={`${fieldId}-source`}>{t("source")}</label><select id={`${fieldId}-source`} required disabled={Boolean(connectorDraft.id)} value={connectorDraft.sourceId} onChange={e => setConnectorDraft({ ...connectorDraft, sourceId: e.target.value })}><option value="">{t("chooseSource")}</option>{sources.data?.map(value => <option key={value.id} value={value.id}>{value.label}</option>)}</select></div>
          <div className="automation-field"><label htmlFor={`${fieldId}-connector-collection`}>{t("collection")}</label><select id={`${fieldId}-connector-collection`} required disabled={Boolean(connectorDraft.id)} value={connectorDraft.collectionId} onChange={e => setConnectorDraft({ ...connectorDraft, collectionId: e.target.value })}><option value="">{t("chooseCollection")}</option>{collections.data?.filter(c => c.canManage).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></div>
          <p className="automation-muted">{t("ownedOnly")}</p><div className="automation-actions"><Button type="button" variant="ghost" onClick={() => setConnectorDraft(null)}>{t("cancel")}</Button><Button type="submit" disabled={connectorSave.isPending}>{t("save")}</Button></div>
        </form> : <ConnectorDetails connector={connectors.data?.find(c => c.id === connectorId)} edit={setConnectorDraft} remove={() => setDeleting({ kind: "connector", id: connectorId })} sync={() => sync.mutate(connectorId)} pending={sync.isPending} />}
        {!connectorDraft && connectorId && <><h3>{t("syncHistory")}</h3>{syncs.isError ? <p role="alert">{labels.error(syncs.error)}</p> : syncs.data?.length ? syncs.data.map(value => <article key={value.id} className="automation-sync"><div className="automation-toolbar"><time>{new Date(value.startedOnUtc).toLocaleString(i18n.language)}</time><span className="automation-status" data-status={value.status}>{labels.status(value.status)}</span></div><dl>{(["imported", "updated", "unchanged", "missing"] as const).map(key => <div key={key}><dt>{t(key)}</dt><dd>{value[key]}</dd></div>)}</dl>{value.errorCode && <p role="alert">{labels.reason(value.errorCode)}</p>}{value.failedRelativePath && <p className="automation-muted">{t("failedFile")}: <bdi>{value.failedRelativePath}</bdi></p>}</article>) : <p>{t("noSyncs")}</p>}</>}
      </section>
    </div>}
    <SourceDialog source={source} close={() => setSource(null)} queryRoot={root} />
    <Dialog open={Boolean(deleting)} onOpenChange={open => { if (!open) setDeleting(null); }}><DialogContent><DialogHeader><DialogTitle>{deleting?.kind === "workflow" ? t("deleteWorkflowTitle") : t("deleteConnectorTitle")}</DialogTitle><DialogDescription>{deleting?.kind === "workflow" ? t("deleteWorkflowDescription") : t("deleteConnectorDescription")}</DialogDescription></DialogHeader><DialogFooter><Button variant="ghost" onClick={() => setDeleting(null)}>{t("cancel")}</Button><Button variant="destructive" disabled={remove.isPending} onClick={() => deleting && remove.mutate(deleting)}>{t("delete")}</Button></DialogFooter></DialogContent></Dialog>
  </main>;
}

function StepEditor({ step, index, steps, collections, queryRoot, change, remove, move }: { step: WorkflowStep; index: number; steps: WorkflowStep[]; collections: KnowledgeCollection[]; queryRoot: readonly unknown[]; change: (value: WorkflowStep) => void; remove: () => void; move: (direction: -1 | 1) => void }) {
  const fieldId = useId();
  const { t } = useTranslation("automation");
  const docs = useQuery({ queryKey: [...queryRoot, "documents", step.collectionId], queryFn: ({ signal }) => getDocuments(step.collectionId, signal), enabled: Boolean(step.collectionId) && step.task !== "retrieve" });
  const needsDocument = step.task === "summarize" || step.task === "extract";
  const hasDependents = !!step.nodeId && steps.some(candidate => candidate.dependsOn?.includes(step.nodeId!));
  return <fieldset className="automation-step"><legend>{t("stepNumber", { number: index + 1 })}</legend><div className="automation-step-actions"><Button type="button" variant="ghost" size="icon-sm" disabled={index === 0} aria-label={t("moveUp")} onClick={() => move(-1)}><ArrowUp /></Button><Button type="button" variant="ghost" size="icon-sm" disabled={index === steps.length - 1} aria-label={t("moveDown")} onClick={() => move(1)}><ArrowDown /></Button><Button type="button" variant="ghost" size="icon-sm" disabled={steps.length === 1 || hasDependents} aria-label={t("removeStep")} onClick={remove}><Trash2 /></Button></div>
    <div className="automation-fields"><div className="automation-field"><label htmlFor={`${fieldId}-name`}>{t("stepName")}</label><Input id={`${fieldId}-name`} required maxLength={80} value={step.name} onChange={e => change({ ...step, name: e.target.value })} /></div><div className="automation-field"><label htmlFor={`${fieldId}-task`}>{t("task")}</label><select id={`${fieldId}-task`} value={step.task} onChange={e => change({ ...step, task: e.target.value as AutomationTask, documentId: null, usePreviousDocument: false, sourceNodeId: null })}>{tasks.map(task => <option key={task} value={task}>{t(task)}</option>)}</select></div></div>
    <div className="automation-field"><label htmlFor={`${fieldId}-collection`}>{t("collection")}</label><select id={`${fieldId}-collection`} required value={step.collectionId} onChange={e => change({ ...step, collectionId: e.target.value, documentId: null, sourceNodeId: null })}><option value="">{t("chooseCollection")}</option>{collections.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></div>
    {step.nodeId && <WorkflowDependencies step={step} steps={steps} change={change} />}
    {step.task !== "retrieve" && <>{!step.nodeId && index > 0 && <label className="automation-check"><input type="checkbox" checked={step.usePreviousDocument} onChange={e => change({ ...step, usePreviousDocument: e.target.checked, documentId: null })} />{t("previousDocument")}</label>}{step.usePreviousDocument || step.sourceNodeId ? <p className="automation-muted">{t(step.sourceNodeId ? "boundSourceHelp" : "previousHelp")}</p> : <div className="automation-field"><label htmlFor={`${fieldId}-document`}>{t("document")}</label><select id={`${fieldId}-document`} required={needsDocument} value={step.documentId ?? ""} onChange={e => change({ ...step, documentId: e.target.value || null })}><option value="">{needsDocument ? t("chooseDocument") : t("allDocuments")}</option>{docs.data?.map(d => <option key={d.id} value={d.id}>{d.title}</option>)}</select></div>}{docs.isError && <p role="alert">{t("sourceUnavailable")}</p>}</>}
    <div className="automation-field"><label htmlFor={`${fieldId}-prompt`}>{t("prompt")}</label><textarea id={`${fieldId}-prompt`} required maxLength={2000} rows={3} value={step.prompt} onChange={e => change({ ...step, prompt: e.target.value })} /></div>
    <div className="automation-fields"><div className="automation-field"><label htmlFor={`${fieldId}-language`}>{t("language")}</label><select id={`${fieldId}-language`} value={step.language} onChange={e => change({ ...step, language: e.target.value as "ar" | "en" })}><option value="ar">{t("arabic")}</option><option value="en">{t("english")}</option></select></div>{!step.documentId && !step.usePreviousDocument && !step.sourceNodeId && <div className="automation-field"><label htmlFor={`${fieldId}-mode`}>{t("retrievalMode")}</label><select id={`${fieldId}-mode`} value={step.retrievalMode ?? ""} onChange={e => change({ ...step, retrievalMode: (e.target.value || null) as WorkflowStep["retrievalMode"] })}><option value="">{t("defaultMode")}</option>{(["lexical", "semantic", "hybrid"] as const).map(mode => <option key={mode} value={mode}>{t(mode)}</option>)}</select></div>}</div>
  </fieldset>;
}

function RunResults({ run, openSource }: { run: WorkflowRun; openSource: (source: Citation) => void }) {
  const { t, status, reason } = useLabels();
  return <section className="automation-results" aria-label={t("runResults")}><h3>{t("runResults")} <span className="automation-status" data-status={run.status}>{status(run.status)}</span></h3>
    <p className="automation-muted">{t("version", { number: run.workflowRevision })}</p>
    {run.requiresReconciliation && <p className="automation-notice" role="status">{t("reviewHint")}</p>}
    {run.steps.map(step => <article key={step.nodeId ?? step.ordinal} className="automation-result"><div className="automation-toolbar"><h4>{step.ordinal + 1}. {step.name}</h4><span className="automation-status" data-status={step.status}>{status(step.status)}</span></div>
      {step.requiresReconciliation && <strong>{t("reviewNeeded")}</strong>}
      {step.nodeId && <p className="automation-muted">{t("stepId")} <bdi dir="ltr">{step.nodeId}</bdi></p>}
      {step.accessRevoked ? <p role="status">{t("revoked")}</p> : <>{step.errorCode && (step.status !== "skipped" || ["condition_not_met", "dependency_unavailable"].includes(step.errorCode)) && <p className="automation-notice">{reason(step.errorCode)}</p>}{step.answer && <p className="automation-answer" dir="auto">{step.answer}</p>}{step.citations.length > 0 && <div className="automation-citations"><h5>{t("sources")}</h5>{step.citations.map(citation => <button type="button" key={citation.chunkId} onClick={() => openSource(citation)}><strong>[{citation.number}] {citation.title}</strong><small>{citation.section}</small><span>{citation.quote}</span></button>)}</div>}</>}</article>)}</section>;
}

function ConnectorDetails({ connector, edit, remove, sync, pending }: { connector?: Connector; edit: (value: Connector) => void; remove: () => void; sync: () => void; pending: boolean }) {
  const { t } = useTranslation("automation");
  return <div className="automation-connector-details"><p>{t("connectorHelp")}</p>{connector && <><div className="automation-toolbar"><h2>{connector.name}</h2><div className="automation-actions"><Button variant="outline" onClick={() => edit(connector)}>{t("edit")}</Button><Button variant="ghost" aria-label={t("delete")} onClick={remove}><Trash2 /></Button><Button disabled={pending} onClick={sync}><RefreshCw className={pending ? "animate-spin" : ""} />{t("sync")}</Button></div></div>{pending && <p role="status">{t("syncing")}</p>}</>}</div>;
}

function SourceDialog({ source, close, queryRoot }: { source: Citation | null; close: () => void; queryRoot: readonly unknown[] }) {
  const { t } = useTranslation("automation");
  const document = useQuery({ queryKey: [...queryRoot, "source", source?.documentId, source?.documentVersion], queryFn: ({ signal }) => getDocument(source!.documentId, signal, source!.documentVersion), enabled: Boolean(source), staleTime: 0, refetchOnMount: "always" });
  return <Dialog open={Boolean(source)} onOpenChange={open => { if (!open) close(); }}><DialogContent><DialogHeader><DialogTitle>{t("openSource")}</DialogTitle><DialogDescription>{t("sources")}</DialogDescription></DialogHeader><DialogBody>{document.isFetching ? <p>{t("loading")}</p> : document.isError ? <p role="alert">{t("sourceUnavailable")}</p> : document.data && <><h3>{document.data.title}</h3>{document.data.sections.map(section => <section key={section.chunkId} className="automation-source-section"><h4>{section.section}</h4><p dir="auto">{section.text}</p></section>)}</>}</DialogBody></DialogContent></Dialog>;
}
