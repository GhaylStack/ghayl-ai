import { useEffect, useRef, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "react-router-dom";
import { useTranslation } from "react-i18next";
import {
  ArrowUpRight, AudioLines, Check, Clock3, FileText, FolderOpen,
  Languages, Loader2, Mic, RefreshCw, ShieldCheck, Sparkles, Upload,
} from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "@/auth/use-auth";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { ApiRequestError } from "@/lib/api-client";
import { getCollections, getDocument, getKnowledgeStatus } from "@/api/knowledge";
import { getMeetingStatus, transcribeMeeting, type MeetingLanguage } from "@/api/meetings";
import { TranscriptReader } from "./transcript-reader";
import "../knowledge/knowledge.css";
import "./meetings.css";

type MeetingSubmission = { collectionId: string; file: File; title: string; language: MeetingLanguage; translateToEnglish: boolean };

export function MeetingsPage() {
  const { user, permissionsHydrated } = useAuth();
  const { t } = useTranslation("meetings");
  if (!permissionsHydrated) return <p role="status">{t("loading")}</p>;
  if (!user?.permissions.includes("Permissions.Knowledge.Read")) {
    return <div className="meetings-page"><h1>{t("title")}</h1><p>{t("noReadPermission")}</p></div>;
  }
  return <MeetingsWorkspace key={`${user.tenant}:${user.id}`} />;
}

function MeetingsWorkspace() {
  const { user } = useAuth();
  const { t } = useTranslation("meetings");
  const navigate = useNavigate();
  const client = useQueryClient();
  const scope = ["knowledge", user?.tenant, user?.id] as const;
  const canManage = user?.permissions.includes("Permissions.Knowledge.Manage") ?? false;
  const canAsk = user?.permissions.includes("Permissions.Knowledge.Ask") ?? false;
  const [collectionId, setCollectionId] = useState<string>();
  const [title, setTitle] = useState("");
  const [language, setLanguage] = useState<MeetingLanguage>("auto");
  const [translationConsent, setTranslationConsent] = useState<{
    file: File; collectionId: string; source: "ar"; target: "en";
  } | "reconfirm" | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [validation, setValidation] = useState("");
  const [result, setResult] = useState<{ id: string; version: number; collectionId: string; duration: number; count: number } | null>(null);
  const request = useRef<AbortController | null>(null);
  const pendingSubmission = useRef<MeetingSubmission | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  useEffect(() => () => { pendingSubmission.current = null; request.current?.abort(); }, []);

  const status = useQuery({ queryKey: [...scope, "meetings-status"], queryFn: ({ signal }) => getMeetingStatus(signal) });
  const knowledge = useQuery({ queryKey: [...scope, "status"], queryFn: ({ signal }) => getKnowledgeStatus(signal) });
  const collections = useQuery({ queryKey: [...scope, "collections"], queryFn: ({ signal }) => getCollections(signal) });
  const managed = (collections.data ?? []).filter((item) => item.canManage);
  // Choose the initial destination once. A refetch must never reroute a selected recording.
  const activeCollection = managed.find((item) => item.id === collectionId);
  if (collectionId === undefined && managed[0]) setCollectionId(managed[0].id);
  if (collectionId && collections.isSuccess && !activeCollection) setCollectionId("");
  // Read the saved source again. Mutation output is not used as a cached transcript.
  const source = useQuery({
    queryKey: [...scope, "meeting-document", result?.collectionId, result?.id, result?.version],
    queryFn: async ({ signal }) => {
      if (!result || !Number.isInteger(result.version) || result.version < 1) throw new Error("Missing transcript revision");
      const document = await getDocument(result.id, signal, result.version);
      if (document.id !== result.id || document.collectionId !== result.collectionId || document.version !== result.version) {
        throw new Error("Transcript revision changed");
      }
      return document;
    },
    enabled: Boolean(result), retry: false, staleTime: 0, refetchOnMount: "always",
    refetchInterval: 30_000, gcTime: 0,
  });
  const transcript = source.isSuccess && !source.isPaused ? source.data : undefined;
  const translationAvailable = status.data?.englishTranslationAvailable === true && language === "ar";
  const translationRequested = translationConsent !== null;
  const consentMatches = translationConsent && translationConsent !== "reconfirm" && translationAvailable &&
    activeCollection?.id === translationConsent.collectionId && file === translationConsent.file &&
    language === translationConsent.source && translationConsent.target === "en";
  if (translationConsent && translationConsent !== "reconfirm" && !consentMatches) setTranslationConsent("reconfirm");
  const needsChoice = translationRequested && !consentMatches;
  const save = useMutation({
    mutationFn: async () => {
      const selected = pendingSubmission.current;
      pendingSubmission.current = null;
      if (!selected) throw new Error("Missing recording submission");
      const { collectionId: destination, ...input } = selected;
      request.current = new AbortController();
      const response = await transcribeMeeting(destination, input, request.current.signal,
        status.data?.processingTimeoutSeconds);
      // Retain only the pointer and non-content metrics in mutation state.
      return { id: response.document.id, version: response.document.version, collectionId: destination,
        duration: response.durationSeconds, count: response.segments.length };
    },
    onSuccess: async (response) => {
      setResult(response);
      setTranslationConsent(null);
      toast.success(t("saved"));
      await client.invalidateQueries({ queryKey: scope });
    },
    onSettled: () => { pendingSubmission.current = null; },
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    setValidation("");
    if (!file || !activeCollection || !canManage || !status.data?.available || needsChoice) return;
    if (file.size > status.data.maxUploadBytes) { setValidation(t("fileTooLarge")); return; }
    const extension = file.name.split(".").at(-1)?.toLowerCase();
    if (!extension || !status.data.supportedFormats.map((format) => format.replace(/^\./, "").toLowerCase()).includes(extension)) {
      setValidation(t("unsupportedFile")); return;
    }
    if (!title.trim()) { setValidation(t("requiredTitle")); return; }
    setResult(null);
    // Keep the recording and title out of the global mutation cache.
    pendingSubmission.current = { collectionId: activeCollection.id, file, title, language, translateToEnglish: translationRequested };
    save.mutate();
  };
  const errorText = (() => {
    if (!save.isError) return "";
    if (save.error instanceof ApiRequestError) {
      if ([400, 413, 422].includes(save.error.status) && save.error.problem?.detail) return save.error.problem.detail;
      if (save.error.status === 503) return t("serviceUnavailable");
      if ([403, 404].includes(save.error.status)) return t("accessChanged");
    }
    return t("transcriptionError");
  })();
  const task = (next: "summarize" | "extract") => {
    if (!transcript) return;
    const query = new URLSearchParams({ collection: transcript.collectionId, document: transcript.id, task: next });
    navigate(`/?${query.toString()}`);
  };
  const configured = status.data?.available === true;
  return (
    <div className="meetings-page">
      <div className="meetings-topline"><span><Mic aria-hidden />{t("eyebrow")}</span>
        <Button variant="ghost" size="sm" onClick={() => { void status.refetch(); void collections.refetch(); if (result) void source.refetch(); }} disabled={save.isPending}>
          <RefreshCw aria-hidden />{t("refresh")}
        </Button>
      </div>
      <header className="meetings-heading"><div><h1>{t("title")}</h1><p>{t("intro")}</p></div>
        <div className={`meetings-status ${configured ? "is-ready" : ""}`} role="status"><span aria-hidden />
          {status.isPending ? t("checking") : configured ? t("ready") : t("unavailable")}
        </div>
      </header>
      <div className="meetings-benefits">
        <span><ShieldCheck aria-hidden />{t("privateProcessing")}</span>
        <span><Languages aria-hidden />{t("languages")}</span>
        <span><Clock3 aria-hidden />{t("timestamped")}</span>
      </div>
      {status.isError && <div className="meetings-notice" role="alert">{t("statusError")}</div>}
      {collections.isError && <div className="meetings-notice" role="alert">{t("collectionsError")}</div>}
      {status.isSuccess && !configured && <div className="meetings-notice" role="status">
        <strong>{t("setupTitle")}</strong><p>{t("setupDescription")}</p>
        <Link to="/knowledge/settings">{t("openSettings")} <ArrowUpRight aria-hidden /></Link>
      </div>}
      <div className="meetings-grid">
        <section className="meetings-card">
          <div className="meetings-card-title"><Upload aria-hidden /><h2>{t("uploadTitle")}</h2></div>
          {!canManage ? <p>{t("noManagePermission")}</p> : managed.length === 0 && !collections.isPending ?
            <div className="meetings-empty"><FolderOpen aria-hidden /><h3>{t("noCollection")}</h3><p>{t("noCollectionDescription")}</p>
              <Button asChild variant="outline"><Link to="/knowledge/library">{t("openLibrary")}</Link></Button>
            </div> : <form onSubmit={submit} className="meetings-form">
              <div className="meetings-field"><label htmlFor="meeting-collection">{t("collection")}</label>
                <select id="meeting-collection" value={activeCollection?.id ?? ""} onChange={(event) => setCollectionId(event.target.value)} disabled={save.isPending || managed.length === 0}>
                  {!activeCollection && <option value="" disabled>{t("chooseCollection")}</option>}
                  {managed.map((item) => <option key={item.id} value={item.id}>{item.name}</option>)}
                </select>
              </div>
              <div className="meetings-field"><label htmlFor="meeting-title">{t("recordingTitle")}</label>
                <Input id="meeting-title" value={title} onChange={(event) => setTitle(event.target.value)} maxLength={240} placeholder={t("titlePlaceholder")} disabled={save.isPending} />
              </div>
              <div className="meetings-field"><label htmlFor="meeting-language">{t("spokenLanguage")}</label>
                <select id="meeting-language" value={language} onChange={(event) => setLanguage(event.target.value as MeetingLanguage)} disabled={save.isPending}>
                  <option value="auto">{t("autoLanguage")}</option><option value="ar">{t("arabic")}</option><option value="en">{t("english")}</option>
                </select>
              </div>
              <div className="meetings-file-picker"><AudioLines aria-hidden /><strong>{file?.name ?? t("chooseRecording")}</strong>
                <p>{t("fileHelp")}</p>
                <Button type="button" variant="outline" onClick={() => fileInput.current?.click()} disabled={save.isPending || !configured}><Upload aria-hidden />{t("chooseFile")}</Button>
                <input ref={fileInput} id="meeting-file" aria-label={t("chooseRecording")} type="file" className="sr-only"
                  accept={status.data?.supportedFormats.map((format) => `.${format.replace(/^\./, "")}`).join(",")}
                  onChange={(event) => { setFile(event.target.files?.[0] ?? null); setValidation(""); save.reset(); }} disabled={save.isPending || !configured} />
                {status.data && <small>{t("limits", { size: Math.round(status.data.maxUploadBytes / 1048576), minutes: Math.round(status.data.maxDurationSeconds / 60) })}</small>}
              </div>
              {translationAvailable && file && activeCollection && <label>
                <input type="checkbox" checked={Boolean(consentMatches)} disabled={save.isPending} onChange={(event) => setTranslationConsent(event.target.checked
                  ? { file, collectionId: activeCollection.id, source: "ar", target: "en" } : null)} />
                {" "}{t("englishTranslationConsent")}
              </label>}
              {needsChoice && <div className="meetings-footnote" role="status">
                <p>{t("chooseModeAgain")}</p>
                <Button type="button" variant="outline" disabled={save.isPending || !activeCollection} onClick={() => setTranslationConsent(null)}>{t("useTranscription")}</Button>
              </div>}
              {(validation || errorText) && <p className="meetings-error" role="alert">{validation || errorText}</p>}
              <Button type="submit" disabled={!configured || !file || !activeCollection || save.isPending || needsChoice}>
                {save.isPending ? <Loader2 className="animate-spin" aria-hidden /> : <AudioLines aria-hidden />}{t(translationRequested
                  ? (save.isPending ? "translating" : "startTranslation") : (save.isPending ? "transcribing" : "start"))}
              </Button>
              <p className="meetings-footnote" role={save.isPending ? "status" : undefined}>{t(save.isPending ? "progressHelp" : "privacyHelp")}</p>
            </form>}
        </section>
        <section className="meetings-card meetings-output" aria-label={t("transcriptTitle")}>
          <div className="meetings-card-title"><FileText aria-hidden /><h2>{t("transcriptTitle")}</h2></div>
          {save.isPending ? <div className="meetings-empty"><Loader2 className="animate-spin" aria-hidden /><h3>{t(translationRequested ? "translating" : "transcribing")}</h3><p>{t("progressHelp")}</p></div> :
            result ? <>
              {source.isPending && !source.isPaused && <p role="status">{t("loadingSource")}</p>}
              {(source.isError || source.isPaused) && <p className="meetings-error" role="alert">{t("sourceUnavailable")}</p>}
              {transcript && <>
                <div className="meetings-result-heading"><Check aria-hidden /><div><h3>{transcript.title}</h3>
                  <p>{t("transcriptMeta", { minutes: Math.ceil(result.duration / 60), count: result.count })}</p></div></div>
                <div className="meetings-result-actions">
                  <Button variant="outline" onClick={() => task("summarize")} disabled={!canAsk || !knowledge.data?.modelAvailable}><Sparkles aria-hidden />{t("summarize")}</Button>
                  <Button variant="outline" onClick={() => task("extract")} disabled={!canAsk || !knowledge.data?.modelAvailable}><FileText aria-hidden />{t("extractActions")}</Button>
                </div>
                {canAsk && !knowledge.data?.modelAvailable && <p className="meetings-footnote">{t("generationUnavailable")}</p>}
                <p className="meetings-footnote">{t("reviewTranscript")}</p>
                <TranscriptReader sections={transcript.sections} />
              </>}
            </> : <div className="meetings-empty"><AudioLines aria-hidden /><h3>{t("emptyTitle")}</h3><p>{t("emptyDescription")}</p>
              <ol><li>{t("stepOne")}</li><li>{t("stepTwo")}</li><li>{t("stepThree")}</li></ol>
            </div>}
        </section>
      </div>
    </div>
  );
}
