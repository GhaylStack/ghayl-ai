import { useRef, useState, type FormEvent, type ReactNode } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import {
  ArrowUp,
  ArrowUpRight,
  BookOpen,
  Bot,
  Check,
  ChevronRight,
  CircleHelp,
  Copy,
  FilePenLine,
  Database,
  FileSearch,
  FileText,
  Folder,
  FolderPlus,
  Globe2,
  Library,
  Loader2,
  LockKeyhole,
  MessageSquare,
  Plus,
  Quote,
  RefreshCw,
  Search,
  Settings2,
  ShieldCheck,
  Sparkles,
  TextSearch,
  Trash2,
  Upload,
  X,
} from "lucide-react";
import { useAuth } from "@/auth/use-auth";
import { SourceReviewPanel } from "./source-review";
import { UserPicker } from "@/components/identity/user-picker";
import { getUserById } from "@/api/identity";
import { ApiRequestError } from "@/lib/api-client";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  Dialog,
  DialogBody,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  Sheet,
  SheetContent,
} from "@/components/ui/dialog";
import { cn } from "@/lib/cn";
import {
  addKnowledgeText,
  askKnowledge,
  createCollection,
  deleteCollection,
  deleteKnowledgeDocument,
  getCollections,
  getConversation,
  getConversations,
  getDocument,
  getDocuments,
  getKnowledgeStatus,
  searchKnowledge,
  updateCollection,
  uploadKnowledgeDocument,
  type Citation,
  type CollectionInput,
  type ConversationMessage,
  type KnowledgeAnswer,
  type KnowledgeCollection,
  type KnowledgeDocument,
  type KnowledgeStatus,
  type KnowledgeTask,
  type RetrievalMode,
} from "@/api/knowledge";
import "./knowledge.css";

const taskDefinitions = [
  {
    task: "answer",
    label: "answerTask",
    description: "assistantAnswerDescription",
    Icon: MessageSquare,
  },
  {
    task: "summarize",
    label: "summarizeTask",
    description: "assistantSummaryDescription",
    Icon: FileText,
  },
  {
    task: "extract",
    label: "extractTask",
    description: "assistantExtractDescription",
    Icon: TextSearch,
  },
] as const;

type SourceSelection = { documentId: string; citation?: Citation };
type DeleteTarget =
  | { kind: "collection"; collection: KnowledgeCollection }
  | { kind: "document"; document: KnowledgeDocument };

// Expected validation failures are localized by the server using Accept-Language.
// Keep unexpected errors generic; do not show upstream/provider diagnostics.
function validationMessage(error: unknown, fallback: string): string {
  if (
    !(error instanceof ApiRequestError) ||
    ![400, 409, 413, 422].includes(error.status)
  )
    return fallback;
  if (error.problem?.detail) return error.problem.detail;
  const errors = error.problem?.errors;
  const messages = Array.isArray(errors)
    ? errors
    : Object.values(errors ?? {}).flat();
  return messages.filter(Boolean).slice(0, 3).join(" ") || fallback;
}

// Only map known ProblemDetails codes. Provider diagnostics stay private.
function unavailableKey(error: ApiRequestError, fallback: "serviceUnavailable" | "searchUnavailable") {
  switch (error.problem?.code) {
    case "The local model is busy. Try again shortly; document search remains available.":
      return "modelBusy";
    case "The semantic search timed out. Select a smaller collection, use lexical search, or retry.":
      return "semanticTimeout";
    default:
      return fallback;
  }
}

export function KnowledgePage() {
  const { user, permissionsHydrated } = useAuth();
  const { t } = useTranslation("knowledge");
  if (!permissionsHydrated) return <Loading label={t("loading")} />;
  if (!user?.permissions.includes("Permissions.Knowledge.Read")) {
    return (
      <EmptyState
        icon={<ShieldCheck />}
        title={t("workspace")}
        description={t("noPermission")}
      />
    );
  }
  // A tenant/subject switch disposes every local draft and in-flight component state.
  return <KnowledgeWorkspace key={`${user.tenant}:${user.id}`} />;
}

function KnowledgeWorkspace() {
  const { user } = useAuth();
  const { t, i18n } = useTranslation("knowledge");
  const navigate = useNavigate();
  const location = useLocation();
  const client = useQueryClient();
  const queryRoot = ["knowledge", user?.tenant, user?.id] as const;
  const canManage =
    user?.permissions.includes("Permissions.Knowledge.Manage") ?? false;
  const canAsk =
    user?.permissions.includes("Permissions.Knowledge.Ask") ?? false;
  const screen = location.pathname.endsWith("/library")
    ? "library"
    : location.pathname.endsWith("/assistants")
      ? "assistants"
      : location.pathname.endsWith("/settings")
        ? "settings"
        : "chat";
  const initialScope = new URLSearchParams(location.search);
  const initialTask: KnowledgeTask = initialScope.get("task") === "summarize"
    ? "summarize" : initialScope.get("task") === "extract" ? "extract" : "answer";
  const [collectionId, setCollectionId] = useState(() => initialScope.get("collection") ?? "");
  const [documentId, setDocumentId] = useState(() => initialScope.get("document") ?? "");
  const [conversationId, setConversationId] = useState("");
  const [task, setTask] = useState<KnowledgeTask>(initialTask);
  const [question, setQuestion] = useState(() => initialTask === "summarize"
    ? t("summaryPrompt") : initialTask === "extract" ? t("extractPrompt") : "");
  const [chatMode, setChatMode] = useState<"chat" | "search">("chat");
  const [searchText, setSearchText] = useState("");
  const [retrievalChoice, setRetrievalChoice] = useState<RetrievalMode | "">("");
  const [searchResults, setSearchResults] = useState<Citation[] | null>(null);
  const [refusal, setRefusal] = useState<KnowledgeAnswer | null>(null);
  const [source, setSource] = useState<SourceSelection | null>(null);
  const [collectionEditor, setCollectionEditor] = useState<
    KnowledgeCollection | "new" | null
  >(null);
  const [uploadOpen, setUploadOpen] = useState(false);
  const [replacement, setReplacement] = useState<KnowledgeDocument | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<DeleteTarget | null>(null);
  const questionRef = useRef<HTMLTextAreaElement>(null);

  const statusQuery = useQuery({
    queryKey: [...queryRoot, "status"],
    queryFn: ({ signal }) => getKnowledgeStatus(signal),
    refetchInterval: 60_000,
  });
  const collectionQuery = useQuery({
    queryKey: [...queryRoot, "collections"],
    queryFn: ({ signal }) => getCollections(signal),
  });
  const historyQuery = useQuery({
    queryKey: [...queryRoot, "conversations"],
    queryFn: ({ signal }) => getConversations(signal),
  });
  const collections = collectionQuery.data ?? [];
  const selectedCollection = collections.find(
    (item) => item.id === collectionId,
  );
  const libraryCollection =
    selectedCollection ?? (screen === "library" ? collections[0] : undefined);
  const effectiveCollectionId =
    screen === "library" ? (libraryCollection?.id ?? "") : collectionId;
  const docsQuery = useQuery({
    queryKey: [...queryRoot, "documents", effectiveCollectionId],
    queryFn: ({ signal }) => getDocuments(effectiveCollectionId, signal),
    enabled: Boolean(effectiveCollectionId),
  });
  const conversationQuery = useQuery({
    queryKey: [...queryRoot, "conversation", conversationId],
    queryFn: ({ signal }) => getConversation(conversationId, signal),
    enabled: Boolean(conversationId),
    staleTime: 0,
    refetchOnMount: "always",
  });

  const refreshKnowledge = async () => {
    await client.invalidateQueries({ queryKey: queryRoot });
  };
  const resetConversation = () => {
    setConversationId("");
    setRefusal(null);
    setQuestion("");
  };
  const chooseScope = (id: string) => {
    setCollectionId(id);
    setDocumentId("");
    setSearchResults(null);
    resetConversation();
  };
  const startTask = (nextTask: KnowledgeTask, document?: KnowledgeDocument) => {
    setTask(nextTask);
    setChatMode("chat");
    setConversationId("");
    setRefusal(null);
    if (document) {
      setCollectionId(document.collectionId);
      setDocumentId(document.id);
    }
    setQuestion(
      nextTask === "summarize"
        ? t("summaryPrompt")
        : nextTask === "extract"
          ? t("extractPrompt")
          : "",
    );
    navigate("/");
    window.setTimeout(() => questionRef.current?.focus(), 0);
  };
  const openConversation = (id: string, scope: string | null) => {
    setConversationId(id);
    setCollectionId(scope ?? "");
    setDocumentId("");
    setQuestion("");
    setRefusal(null);
    setChatMode("chat");
    setTask("answer");
    navigate("/");
  };

  const ask = useMutation({
    mutationFn: () =>
      askKnowledge({
        question: question.trim(),
        task,
        language: i18n.resolvedLanguage?.startsWith("ar") ? "ar" : "en",
        ...(retrievalChoice ? { retrievalMode: retrievalChoice } : {}),
        ...(collectionId ? { collectionId } : {}),
        ...(documentId ? { documentId } : {}),
        ...(conversationId ? { conversationId } : {}),
      }),
    onSuccess: async (answer) => {
      setRefusal(answer.refused ? answer : null);
      if (answer.conversationId) {
        await client.fetchQuery({
          queryKey: [...queryRoot, "conversation", answer.conversationId],
          queryFn: ({ signal }) =>
            getConversation(answer.conversationId, signal),
          staleTime: 0,
        });
        setConversationId(answer.conversationId);
      }
      if (!answer.refused) setQuestion("");
      await client.invalidateQueries({
        queryKey: [...queryRoot, "conversations"],
      });
    },
  });
  const search = useMutation({
    mutationFn: () =>
      searchKnowledge({
        query: searchText.trim(),
        ...(collectionId ? { collectionId } : {}),
        limit: 10,
        ...(retrievalChoice ? { mode: retrievalChoice } : {}),
      }),
    onSuccess: setSearchResults,
  });
  const remove = useMutation({
    mutationFn: async () => {
      if (!deleteTarget) return;
      if (deleteTarget.kind === "document")
        await deleteKnowledgeDocument(deleteTarget.document.id);
      else await deleteCollection(deleteTarget.collection.id);
    },
    onSuccess: async () => {
      toast.success(
        t(
          deleteTarget?.kind === "document"
            ? "documentDeleted"
            : "collectionDeleted",
        ),
      );
      if (
        deleteTarget?.kind === "collection" &&
        deleteTarget.collection.id === collectionId
      )
        chooseScope("");
      if (
        deleteTarget?.kind === "document" &&
        deleteTarget.document.id === documentId
      )
        setDocumentId("");
      setDeleteTarget(null);
      setSource(null);
      setSearchResults(null);
      await refreshKnowledge();
    },
  });

  // The browser deadline may expire before the server returns its own status.
  const failureMessage = (error: unknown, action: "ask" | "search") => {
    if (error instanceof DOMException && error.name === "TimeoutError")
      return t(action === "ask" ? "answerWaitExpired" : "searchWaitExpired");
    if (error instanceof ApiRequestError && error.status === 503)
      return t(unavailableKey(error, action === "ask" ? "serviceUnavailable" : "searchUnavailable"));
    return action === "ask" ? t("answerError") : validationMessage(error, t("loadError"));
  };

  const busy = ask.isPending;
  const modelReady = statusQuery.data?.modelAvailable === true;
  const configuredRetrieval = statusQuery.data?.retrievalMode ?? "";
  const activeRetrieval = retrievalChoice || configuredRetrieval;
  const retrievalLabel = (mode: string) =>
    t(mode === "lexical" || mode === "semantic" || mode === "hybrid" ? mode : "checkingSearch");
  const retrievalReady =
    activeRetrieval === "lexical" || statusQuery.data?.embeddingAvailable === true;
  const taskNeedsDocument = task !== "answer";
  const canSubmit =
    canAsk &&
    modelReady &&
    (Boolean(documentId) || retrievalReady) &&
    question.trim().length > 0 &&
    (!taskNeedsDocument || Boolean(documentId)) &&
    !busy;
  const hasMessages = Boolean(conversationQuery.data?.messages.length);
  const submitQuestion = (event: FormEvent) => {
    event.preventDefault();
    if (canSubmit) ask.mutate();
  };
  const label =
    screen === "library"
      ? t("library")
      : screen === "assistants"
        ? t("assistants")
        : screen === "settings"
          ? t("settings")
          : t("chat");

  return (
    <div className="knowledge-workspace">
      <div className="knowledge-toolbar">
        <div className="knowledge-breadcrumb">
          <Sparkles aria-hidden />
          <span>{t("brand")}</span>
          <ChevronRight className="rtl:rotate-180" aria-hidden />
          <strong>{label}</strong>
        </div>
        <div className="knowledge-toolbar-end">
          <span className="knowledge-version">{t("preview")}</span>
          <button
            className={cn("knowledge-model-chip", modelReady && "is-ready")}
            onClick={() => navigate("/knowledge/settings")}
            type="button"
          >
            <span aria-hidden />
            <span>
              {statusQuery.isPending
                ? t("checkingModel")
                : modelReady
                  ? t("modelOnline")
                  : t("modelOffline")}
            </span>
          </button>
        </div>
      </div>

      {screen === "chat" && (
        <div className="knowledge-chat-layout">
          <aside className="knowledge-context" aria-label={t("scope")}>
            <Button
              variant="outline"
              className="knowledge-new-chat"
              onClick={() => {
                resetConversation();
                setChatMode("chat");
              }}
              disabled={busy}
            >
              <Plus />
              {t("newConversation")}
            </Button>
            <div className="knowledge-context-label">
              <Library aria-hidden />
              <span>{t("scope")}</span>
            </div>
            <label className="sr-only" htmlFor="chat-collection">
              {t("scope")}
            </label>
            <select
              id="chat-collection"
              className="knowledge-select"
              value={collectionId}
              onChange={(event) => chooseScope(event.target.value)}
              disabled={busy}
            >
              <option value="">{t("allCollections")}</option>
              {collections.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.name}
                </option>
              ))}
            </select>
            {statusQuery.data && (
              <>
                <label className="knowledge-context-label" htmlFor="knowledge-retrieval-mode">
                  <Search aria-hidden />
                  {t("retrievalMethod")}
                </label>
                <select
                  id="knowledge-retrieval-mode"
                  className="knowledge-select"
                  value={retrievalChoice}
                  disabled={busy || search.isPending}
                  onChange={(event) => {
                    setRetrievalChoice(event.target.value as RetrievalMode | "");
                    setSearchResults(null);
                    search.reset();
                    ask.reset();
                  }}
                >
                  <option value="">{t("defaultRetrieval", { mode: retrievalLabel(configuredRetrieval) })}</option>
                  <option value="lexical">{t("lexical")}</option>
                  {statusQuery.data.embeddingModel && (
                    <>
                      <option value="semantic">{t("semantic")}</option>
                      <option value="hybrid">{t("hybrid")}</option>
                    </>
                  )}
                </select>
                {!retrievalReady && (
                  <p className="knowledge-scope-note" role="status">{t("embeddingOfflineDescription")}</p>
                )}
              </>
            )}
            {collectionQuery.isError && (
              <InlineError
                text={t("loadError")}
                onRetry={() => void collectionQuery.refetch()}
              />
            )}
            <div className="knowledge-scope-note">
              <ShieldCheck aria-hidden />
              <p>{t("sessionOnly")}</p>
            </div>
            <div className="knowledge-context-label knowledge-history-label">
              <MessageSquare aria-hidden />
              <span>{t("recentConversations")}</span>
            </div>
            <div className="knowledge-history">
              {historyQuery.isPending ? (
                <Loading label={t("loading")} />
              ) : historyQuery.isError ? (
                <InlineError
                  text={t("loadError")}
                  onRetry={() => void historyQuery.refetch()}
                />
              ) : (historyQuery.data?.length ?? 0) === 0 ? (
                <p className="knowledge-muted text-xs">
                  {t("noConversations")}
                </p>
              ) : (
                historyQuery.data?.map((item) => (
                  <button
                    className={cn(
                      "knowledge-history-item",
                      conversationId === item.id && "is-active",
                    )}
                    key={item.id}
                    type="button"
                    disabled={busy}
                    onClick={() => openConversation(item.id, item.collectionId)}
                    title={item.title}
                  >
                    <MessageSquare aria-hidden />
                    <span>{item.title}</span>
                  </button>
                ))
              )}
            </div>
            <details className="knowledge-mobile-history">
              <summary>{t("recentConversations")}</summary>
              <div>
                {historyQuery.data?.map((item) => (
                  <button
                    className="knowledge-history-item"
                    key={item.id}
                    type="button"
                    disabled={busy}
                    onClick={() => openConversation(item.id, item.collectionId)}
                  >
                    <MessageSquare aria-hidden />
                    <span>{item.title}</span>
                  </button>
                ))}
                {historyQuery.data?.length === 0 && (
                  <p>{t("noConversations")}</p>
                )}
              </div>
            </details>
            <p className="knowledge-context-footer">{t("knowledgeFooter")}</p>
          </aside>

          <section
            className="knowledge-conversation"
            aria-label={t("conversation")}
          >
            <div
              className="knowledge-mode-switch"
              role="group"
              aria-label={t("workspace")}
            >
              <button
                type="button"
                aria-pressed={chatMode === "chat"}
                className={chatMode === "chat" ? "is-active" : ""}
                onClick={() => setChatMode("chat")}
              >
                <Sparkles aria-hidden />
                {t("chatTab")}
              </button>
              <button
                type="button"
                aria-pressed={chatMode === "search"}
                className={chatMode === "search" ? "is-active" : ""}
                onClick={() => setChatMode("search")}
              >
                <Search aria-hidden />
                {t("searchTab")}
              </button>
            </div>
            {chatMode === "search" ? (
              <div className="knowledge-search-panel">
                <SectionHeading
                  icon={<Search />}
                  title={t("search")}
                  description={t("searchHint")}
                />
                <form
                  className="knowledge-search-form"
                  onSubmit={(event) => {
                    event.preventDefault();
                    if (searchText.trim() && retrievalReady) search.mutate();
                  }}
                >
                  <label className="sr-only" htmlFor="knowledge-search">
                    {t("search")}
                  </label>
                  <Input
                    id="knowledge-search"
                    value={searchText}
                    placeholder={t("searchPlaceholder")}
                    onChange={(event) => setSearchText(event.target.value)}
                    maxLength={2000}
                  />
                  <Button
                    type="submit"
                    disabled={search.isPending || !searchText.trim() || !retrievalReady}
                  >
                    {search.isPending ? (
                      <Loader2 className="animate-spin" />
                    ) : (
                      <Search />
                    )}
                    {t("searchAction")}
                  </Button>
                </form>
                {search.isError && (
                  <InlineError
                    text={failureMessage(search.error, "search")}
                    onRetry={() => search.mutate()}
                  />
                )}
                <div aria-live="polite">
                  {searchResults?.length === 0 && (
                    <EmptyState icon={<FileSearch />} title={t("noResults")} />
                  )}
                  {searchResults && searchResults.length > 0 && (
                    <>
                      <div className="knowledge-results-heading">
                        <h2>{t("searchResults")}</h2>
                        <Button
                          size="sm"
                          variant="ghost"
                          onClick={() => {
                            setSearchResults(null);
                            setSearchText("");
                          }}
                        >
                          <X />
                          {t("resetSearch")}
                        </Button>
                      </div>
                      <div className="knowledge-search-results">
                        {searchResults.map((citation) => (
                          <SourceCard
                            key={citation.chunkId}
                            citation={citation}
                            expanded
                            onOpen={() =>
                              setSource({
                                documentId: citation.documentId,
                                citation,
                              })
                            }
                          />
                        ))}
                      </div>
                    </>
                  )}
                </div>
              </div>
            ) : (
              <>
                {conversationQuery.isFetching && conversationId ? (
                  <Loading label={t("loading")} />
                ) : conversationQuery.isError && conversationId ? (
                  <InlineError
                    text={t("loadError")}
                    onRetry={() => void conversationQuery.refetch()}
                  />
                ) : hasMessages ? (
                  <div className="knowledge-messages" aria-live="polite">
                    {conversationQuery.data?.messages.map((message) => (
                      <Message
                        key={message.id}
                        message={message}
                        onSource={(citation) =>
                          setSource({
                            documentId: citation.documentId,
                            citation,
                          })
                        }
                      />
                    ))}
                  </div>
                ) : (
                  <div className="knowledge-welcome">
                    <div className="knowledge-symbol" aria-hidden>
                      <Sparkles />
                    </div>
                    <p className="knowledge-eyebrow">{t("eyebrow")}</p>
                    <h1>{t("title")}</h1>
                    <p className="knowledge-welcome-intro">{t("intro")}</p>
                    <div className="knowledge-start-grid">
                      <StartCard
                        icon={<MessageSquare />}
                        title={t("startQuestion")}
                        description={t("startQuestionDescription")}
                        onClick={() => startTask("answer")}
                      />
                      <StartCard
                        icon={<FileText />}
                        title={t("startSummary")}
                        description={t("startSummaryDescription")}
                        onClick={() => startTask("summarize")}
                      />
                      <StartCard
                        icon={<TextSearch />}
                        title={t("startExtract")}
                        description={t("startExtractDescription")}
                        onClick={() => startTask("extract")}
                      />
                      <StartCard
                        icon={<FolderPlus />}
                        title={t("startLibrary")}
                        description={t("startLibraryDescription")}
                        onClick={() => navigate("/knowledge/library")}
                      />
                    </div>
                  </div>
                )}
                <div className="knowledge-compose-area">
                  {!modelReady && !statusQuery.isPending && (
                    <div className="knowledge-offline-note" role="status">
                      <CircleHelp aria-hidden />
                      <p>{t("offlineDescription")}</p>
                    </div>
                  )}
                  {refusal && (
                    <div className="knowledge-notice" role="status">
                      <ShieldCheck aria-hidden />
                      <p>
                        {t(
                          refusal.reason === "access_changed"
                            ? "historyRevoked"
                            : "noEvidence",
                        )}
                      </p>
                    </div>
                  )}
                  {ask.isError && (
                    <InlineError
                      text={failureMessage(ask.error, "ask")}
                    />
                  )}
                  <form
                    onSubmit={submitQuestion}
                    className="knowledge-composer"
                  >
                    <div className="knowledge-composer-options">
                      <label className="sr-only" htmlFor="knowledge-task">
                        {t("task")}
                      </label>
                      <select
                        id="knowledge-task"
                        className="knowledge-select knowledge-select-compact"
                        value={task}
                        onChange={(event) => {
                          const value = event.target.value as KnowledgeTask;
                          setTask(value);
                          if (value !== "answer" && !question.trim())
                            setQuestion(
                              t(
                                value === "summarize"
                                  ? "summaryPrompt"
                                  : "extractPrompt",
                              ),
                            );
                        }}
                        disabled={busy}
                      >
                        {taskDefinitions.map((item) => (
                          <option key={item.task} value={item.task}>
                            {t(item.label)}
                          </option>
                        ))}
                      </select>
                      {collectionId && (
                        <>
                          <label
                            className="sr-only"
                            htmlFor="knowledge-document"
                          >
                            {t("document")}
                          </label>
                          <select
                            id="knowledge-document"
                            className="knowledge-select knowledge-select-compact"
                            value={documentId}
                            onChange={(event) =>
                              setDocumentId(event.target.value)
                            }
                            disabled={busy}
                          >
                            <option value="">
                              {t(
                                taskNeedsDocument
                                  ? "selectDocument"
                                  : "allDocuments",
                              )}
                            </option>
                            {docsQuery.data?.map((item) => (
                              <option key={item.id} value={item.id}>
                                {item.title}
                              </option>
                            ))}
                          </select>
                        </>
                      )}
                    </div>
                    {taskNeedsDocument && !documentId && (
                      <p className="knowledge-composer-help">
                        {t("chooseDocumentNotice")}
                      </p>
                    )}
                    <label className="sr-only" htmlFor="knowledge-question">
                      {t("questionLabel")}
                    </label>
                    <textarea
                      id="knowledge-question"
                      ref={questionRef}
                      rows={3}
                      value={question}
                      onChange={(event) => setQuestion(event.target.value)}
                      placeholder={t("questionPlaceholder")}
                      maxLength={2000}
                      disabled={busy || !canAsk}
                    />
                    <div className="knowledge-composer-footer">
                      <span>
                        <LockKeyhole aria-hidden />
                        {t("grounded")}
                      </span>
                      <Button
                        type="submit"
                        disabled={!canSubmit}
                        aria-label={t("send")}
                      >
                        {busy ? (
                          <Loader2 className="animate-spin" />
                        ) : (
                          <ArrowUp />
                        )}
                        {t(busy ? "working" : "send")}
                      </Button>
                    </div>
                  </form>
                  <p className="knowledge-composer-disclaimer">
                    {t("citationNote")}
                  </p>
                </div>
              </>
            )}
          </section>
        </div>
      )}

      {screen === "library" && (
        <section className="knowledge-library">
          <div className="knowledge-section-header">
            <SectionHeading
              icon={<Library />}
              title={t("collectionTitle")}
              description={t("collectionIntro")}
            />
            <Button
              onClick={() => setCollectionEditor("new")}
              disabled={!canManage}
            >
              <Plus />
              {t("newCollection")}
            </Button>
          </div>
          {collectionQuery.isPending ? (
            <Loading label={t("loading")} />
          ) : collectionQuery.isError ? (
            <InlineError
              text={t("loadError")}
              onRetry={() => void collectionQuery.refetch()}
            />
          ) : collections.length === 0 ? (
            <EmptyState
              icon={<FolderPlus />}
              title={t("emptyCollections")}
              description={t("emptyCollectionsBody")}
              action={
                canManage && (
                  <Button onClick={() => setCollectionEditor("new")}>
                    <Plus />
                    {t("newCollection")}
                  </Button>
                )
              }
            />
          ) : (
            <div className="knowledge-library-layout">
              <aside
                className="knowledge-collections"
                aria-label={t("collections")}
              >
                <div className="knowledge-list-heading">
                  <h2>{t("collections")}</h2>
                  <span>{collections.length}</span>
                </div>
                {collections.map((item) => (
                  <button
                    key={item.id}
                    type="button"
                    className={cn(
                      "knowledge-collection",
                      libraryCollection?.id === item.id && "is-active",
                    )}
                    onClick={() => chooseScope(item.id)}
                  >
                    <Folder aria-hidden />
                    <span>
                      <strong>{item.name}</strong>
                      <small>
                        {item.documentCount} {t("documents")}
                      </small>
                    </span>
                    {item.visibility === "tenant" ? (
                      <Globe2
                        className="knowledge-access-icon"
                        aria-label={t("tenant")}
                      />
                    ) : (
                      <LockKeyhole
                        className="knowledge-access-icon"
                        aria-label={t("private")}
                      />
                    )}
                  </button>
                ))}
              </aside>
              <div className="knowledge-documents">
                {libraryCollection && (
                  <>
                    <div className="knowledge-collection-header">
                      <div>
                        <div className="knowledge-collection-title">
                          <h2>{libraryCollection.name}</h2>
                          <span className="knowledge-access-badge">
                            {libraryCollection.visibility === "tenant" ? (
                              <Globe2 />
                            ) : (
                              <LockKeyhole />
                            )}
                            {t(libraryCollection.visibility)}
                          </span>
                        </div>
                        {libraryCollection.description && (
                          <p className="knowledge-muted">
                            {libraryCollection.description}
                          </p>
                        )}
                      </div>
                      <div className="knowledge-collection-actions">
                        {libraryCollection.canManage && canManage && (
                          <>
                            <Button
                              variant="ghost"
                              size="icon"
                              onClick={() =>
                                setCollectionEditor(libraryCollection)
                              }
                              aria-label={t("manageCollection")}
                            >
                              <Settings2 />
                            </Button>
                            <Button
                              onClick={() => {
                                if (!collectionId)
                                  setCollectionId(libraryCollection.id);
                                setReplacement(null);
                                setUploadOpen(true);
                              }}
                            >
                              <Upload />
                              {t("addDocument")}
                            </Button>
                          </>
                        )}
                      </div>
                    </div>
                    {docsQuery.isPending ? (
                      <Loading label={t("loading")} />
                    ) : docsQuery.isError ? (
                      <InlineError
                        text={t("loadError")}
                        onRetry={() => void docsQuery.refetch()}
                      />
                    ) : !docsQuery.data?.length ? (
                      <EmptyState
                        icon={<FileText />}
                        title={t("emptyDocuments")}
                        description={t("emptyDocumentsBody")}
                      />
                    ) : (
                      <div className="knowledge-document-list">
                        {docsQuery.data.map((document) => (
                          <article
                            className="knowledge-document"
                            key={document.id}
                          >
                            <div className="knowledge-document-icon">
                              <FileText aria-hidden />
                            </div>
                            <div className="knowledge-document-info">
                              <button
                                type="button"
                                className="knowledge-document-title"
                                onClick={() =>
                                  setSource({ documentId: document.id })
                                }
                              >
                                {document.title}
                              </button>
                              <p>{document.fileName}</p>
                              <div className="knowledge-document-meta">
                                <span className="knowledge-ready">
                                  <Check />
                                  {t("ready")}
                                </span>
                                <span>
                                  {t("chunks", { count: document.chunkCount })}
                                </span>
                                <span>
                                  {t("version", { version: document.version })}
                                </span>
                              </div>
                            </div>
                            <div className="knowledge-document-actions">
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => startTask("summarize", document)}
                                aria-label={t("summarizeTask")}
                              >
                                <Sparkles />
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() =>
                                  setSource({ documentId: document.id })
                                }
                                aria-label={t("openDocument")}
                              >
                                <BookOpen />
                              </Button>
                              {libraryCollection.canManage && canManage && (
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  onClick={() => {
                                    setCollectionId(libraryCollection.id);
                                    setReplacement(document);
                                    setUploadOpen(true);
                                  }}
                                  aria-label={t("replaceDocument")}
                                >
                                  <FilePenLine />
                                </Button>
                              )}
                              {libraryCollection.canManage && canManage && (
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  onClick={() =>
                                    setDeleteTarget({
                                      kind: "document",
                                      document,
                                    })
                                  }
                                  aria-label={t("deleteDocument")}
                                >
                                  <Trash2 />
                                </Button>
                              )}
                            </div>
                          </article>
                        ))}
                      </div>
                    )}
                  </>
                )}
              </div>
            </div>
          )}
        </section>
      )}

      {screen === "assistants" && (
        <section className="knowledge-assistants">
          <SectionHeading
            icon={<Bot />}
            title={t("assistantTitle")}
            description={t("assistantIntro")}
          />
          <div className="knowledge-assistant-grid">
            {taskDefinitions.map(
              ({
                task: assistantTask,
                label: taskLabel,
                description,
                Icon,
              }) => (
                <article
                  className="knowledge-assistant-card"
                  key={assistantTask}
                >
                  <span className="knowledge-assistant-number">
                    {String(
                      taskDefinitions.findIndex(
                        (item) => item.task === assistantTask,
                      ) + 1,
                    ).padStart(2, "0")}
                  </span>
                  <div className="knowledge-assistant-icon">
                    <Icon />
                  </div>
                  <span className="knowledge-eyebrow">{t("bounded")}</span>
                  <h2>{t(taskLabel)}</h2>
                  <p>{t(description)}</p>
                  <div className="knowledge-assistant-scope">
                    <ShieldCheck />
                    {t("taskScope")}
                  </div>
                  <Button
                    variant="outline"
                    onClick={() => startTask(assistantTask)}
                    disabled={!canAsk}
                  >
                    {t("assistantAction")}
                    <ArrowUpRight className="rtl:-scale-x-100" />
                  </Button>
                </article>
              ),
            )}
          </div>
          <div className="knowledge-roadmap-note">
            <div>
              <h2>{t("comingLater")}</h2>
              <p>{t("laterDescription")}</p>
            </div>
            <Database aria-hidden />
          </div>
        </section>
      )}

      {screen === "settings" && (
        <section className="knowledge-settings">
          <div className="knowledge-section-header">
            <SectionHeading
              icon={<Settings2 />}
              title={t("modelTitle")}
              description={t("modelIntro")}
            />
            <Button
              variant="outline"
              onClick={() => void statusQuery.refetch()}
              disabled={statusQuery.isFetching}
            >
              <RefreshCw
                className={statusQuery.isFetching ? "animate-spin" : ""}
              />
              {t("refreshStatus")}
            </Button>
          </div>
          {statusQuery.isPending ? (
            <Loading label={t("loading")} />
          ) : statusQuery.isError ? (
            <InlineError
              text={t("loadError")}
              onRetry={() => void statusQuery.refetch()}
            />
          ) : (
            statusQuery.data && (
              <>
                <div className="knowledge-status-grid">
                  <div className="knowledge-service-card">
                    <div className="knowledge-service-icon">
                      <Sparkles />
                    </div>
                    <h2>{t("generation")}</h2>
                    <p
                      className={cn(
                        "knowledge-status-label",
                        modelReady && "is-ready",
                      )}
                    >
                      {t(modelReady ? "modelOnline" : "modelOffline")}
                    </p>
                    <dl>
                      <div>
                        <dt>{t("model")}</dt>
                        <dd dir="ltr">
                          {statusQuery.data.model || t("notConfigured")}
                        </dd>
                      </div>
                      <div>
                        <dt>{t("provider")}</dt>
                        <dd dir="ltr">
                          {statusQuery.data.generationProvider ||
                            t("notConfigured")}
                        </dd>
                      </div>
                    </dl>
                    <p className="knowledge-muted">{t("providerHelp")}</p>
                  </div>
                  <div className="knowledge-service-card">
                    <div className="knowledge-service-icon">
                      <Search />
                    </div>
                    <h2>{t("retrieval")}</h2>
                    <p className={cn("knowledge-status-label", (configuredRetrieval === "lexical" || statusQuery.data.embeddingAvailable === true) && "is-ready")}>
                      {retrievalLabel(configuredRetrieval)}
                    </p>
                    <dl>
                      {statusQuery.data.embeddingModel && (
                        <>
                          <div>
                            <dt>{t("embeddingModel")}</dt>
                            <dd dir="ltr">{statusQuery.data.embeddingModel}</dd>
                          </div>
                          <div>
                            <dt>{t("status")}</dt>
                            <dd>{t(statusQuery.data.embeddingAvailable ? "embeddingOnline" : "embeddingOffline")}</dd>
                          </div>
                        </>
                      )}
                      <div>
                        <dt>{t("supported")}</dt>
                        <dd dir="ltr">
                          {statusQuery.data.supportedFormats.join(", ")}
                        </dd>
                      </div>
                      <div>
                        <dt>{t("uploadLimit")}</dt>
                        <dd>
                          {t("megabytes", {
                            size: Math.round(
                              statusQuery.data.maxUploadBytes / 1024 / 1024,
                            ),
                          })}
                        </dd>
                      </div>
                    </dl>
                    <p className="knowledge-muted">{t("searchHint")}</p>
                  </div>
                  {statusQuery.data.ocr && (
                    <div className="knowledge-service-card">
                      <div className="knowledge-service-icon"><FileSearch /></div>
                      <h2>{t("ocrTitle")}</h2>
                      <p className={cn("knowledge-status-label", statusQuery.data.ocr.imagesAvailable && "is-ready")}>
                        {t(statusQuery.data.ocr.imagesAvailable ? "ocrReady" : "ocrUnavailable")}
                      </p>
                      <dl>
                        <div><dt>{t("ocrImages")}</dt><dd>{t(statusQuery.data.ocr.imagesAvailable ? "ocrReady" : "ocrUnavailable")}</dd></div>
                        <div><dt>{t("ocrScannedPdf")}</dt><dd>{t(statusQuery.data.ocr.scannedPdfAvailable ? "ocrReady" : "ocrUnavailable")}</dd></div>
                      </dl>
                      <p className="knowledge-muted">{t("ocrExplain")}</p>
                    </div>
                  )}
                </div>
                <div className="knowledge-service-summary">
                  <ShieldCheck />
                  <div>
                    <h2>{t("availableNow")}</h2>
                    <p>{t("availableDescription")}</p>
                  </div>
                </div>
                <div className="knowledge-boundaries">
                  <h2>{t("limitsTitle")}</h2>
                  <p>{t(configuredRetrieval === "lexical" ? "lexicalLimitsDescription" : "limitsDescription")}</p>
                  <h2>{t("comingLater")}</h2>
                  <p>{t("laterDescription")}</p>
                </div>
              </>
            )
          )}
        </section>
      )}

      <SourceDrawer
        key={
          source
            ? `${source.documentId}:${source.citation?.documentVersion ?? "latest"}:${source.citation?.chunkId ?? "all"}`
            : "closed"
        }
        selection={source}
        onClose={() => setSource(null)}
        queryRoot={queryRoot}
      />
      {collectionEditor !== null && (
        <CollectionEditor
          collection={collectionEditor === "new" ? undefined : collectionEditor}
          onClose={() => setCollectionEditor(null)}
          onSaved={async (collection) => {
            setCollectionId(collection.id);
            setCollectionEditor(null);
            await refreshKnowledge();
          }}
          onDelete={
            collectionEditor === "new"
              ? undefined
              : () => {
                  setDeleteTarget({
                    kind: "collection",
                    collection: collectionEditor,
                  });
                  setCollectionEditor(null);
                }
          }
        />
      )}
      {uploadOpen && libraryCollection && (
        <UploadDialog
          key={replacement?.id ?? "new"}
          collection={libraryCollection}
          replacement={replacement ?? undefined}
          status={statusQuery.data}
          onClose={() => setUploadOpen(false)}
          onSaved={async () => {
            setUploadOpen(false);
            setReplacement(null);
            setSource(null);
            setSearchResults(null);
            await refreshKnowledge();
          }}
        />
      )}
      <Dialog
        open={deleteTarget !== null}
        onOpenChange={(open) => {
          if (!open && !remove.isPending) setDeleteTarget(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("confirmDelete")}</DialogTitle>
            <DialogDescription>
              {deleteTarget &&
                t(
                  deleteTarget.kind === "document"
                    ? "deleteDocumentConfirm"
                    : "deleteCollectionConfirm",
                  {
                    name:
                      deleteTarget.kind === "document"
                        ? deleteTarget.document.title
                        : deleteTarget.collection.name,
                  },
                )}
            </DialogDescription>
          </DialogHeader>
          {remove.isError && (
            <DialogBody>
              <InlineError text={t("mutationError")} />
            </DialogBody>
          )}
          <DialogFooter>
            <Button
              variant="outline"
              onClick={() => setDeleteTarget(null)}
              disabled={remove.isPending}
            >
              {t("cancel")}
            </Button>
            <Button
              variant="destructive"
              disabled={remove.isPending}
              onClick={() => remove.mutate()}
            >
              {remove.isPending ? (
                <Loader2 className="animate-spin" />
              ) : (
                <Trash2 />
              )}
              {t("delete")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}

function SectionHeading({
  icon,
  title,
  description,
}: {
  icon: ReactNode;
  title: string;
  description?: string;
}) {
  return (
    <div className="knowledge-heading">
      <span className="knowledge-heading-icon" aria-hidden>
        {icon}
      </span>
      <h1>{title}</h1>
      {description && <p>{description}</p>}
    </div>
  );
}
function Loading({ label }: { label: string }) {
  return (
    <div className="knowledge-loading" role="status">
      <Loader2 className="animate-spin" aria-hidden />
      <span>{label}</span>
    </div>
  );
}
function EmptyState({
  icon,
  title,
  description,
  action,
}: {
  icon: ReactNode;
  title: string;
  description?: string;
  action?: ReactNode;
}) {
  return (
    <div className="knowledge-empty">
      <span className="knowledge-empty-icon" aria-hidden>
        {icon}
      </span>
      <h2>{title}</h2>
      {description && <p>{description}</p>}
      {action}
    </div>
  );
}
function InlineError({
  text,
  onRetry,
}: {
  text: string;
  onRetry?: () => void;
}) {
  const { t } = useTranslation("knowledge");
  return (
    <div className="knowledge-error" role="alert">
      <CircleHelp aria-hidden />
      <span>{text}</span>
      {onRetry && (
        <Button variant="ghost" size="sm" onClick={onRetry}>
          {t("retry")}
        </Button>
      )}
    </div>
  );
}
function StartCard({
  icon,
  title,
  description,
  onClick,
}: {
  icon: ReactNode;
  title: string;
  description: string;
  onClick: () => void;
}) {
  return (
    <button type="button" className="knowledge-start-card" onClick={onClick}>
      <span className="knowledge-start-icon" aria-hidden>
        {icon}
      </span>
      <strong>{title}</strong>
      <span>{description}</span>
      <ArrowUpRight
        className="knowledge-start-arrow rtl:-scale-x-100"
        aria-hidden
      />
    </button>
  );
}
function SourceCard({
  citation,
  onOpen,
  expanded = false,
}: {
  citation: Citation;
  onOpen: () => void;
  expanded?: boolean;
}) {
  const { t } = useTranslation("knowledge");
  return (
    <button
      type="button"
      className={cn("knowledge-source-card", expanded && "is-expanded")}
      onClick={onOpen}
    >
      <span className="knowledge-source-number">{citation.number}</span>
      <span className="knowledge-source-body">
        <strong>{citation.title}</strong>
        <small>
          {citation.pageNumber
            ? t("page", { page: citation.pageNumber })
            : citation.section
              ? t("section", { section: citation.section })
              : citation.fileName}
          <span> · {t("version", { version: citation.documentVersion })}</span>
        </small>
        {expanded && (
          <span className="knowledge-source-quote">{citation.quote}</span>
        )}
      </span>
      <ArrowUpRight className="rtl:-scale-x-100" aria-hidden />
    </button>
  );
}
function Message({
  message,
  onSource,
}: {
  message: ConversationMessage;
  onSource: (citation: Citation) => void;
}) {
  const { t } = useTranslation("knowledge");
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(message.answer);
      toast.success(t("copied"));
    } catch {
      toast.error(t("copyError"));
    }
  };
  return (
    <article className="knowledge-turn">
      <div className="knowledge-question-message">
        <span>{t("you")}</span>
        <p dir="auto">{message.question}</p>
      </div>
      <div className="knowledge-answer-message">
        <div className="knowledge-answer-heading">
          <span className="knowledge-answer-icon">
            <Sparkles aria-hidden />
          </span>
          <strong>{t("assistantName")}</strong>
          {!message.accessRevoked && (
            <Button
              variant="ghost"
              size="icon"
              onClick={() => void copy()}
              aria-label={t("copy")}
            >
              <Copy />
            </Button>
          )}
        </div>
        {message.accessRevoked ? (
          <p className="knowledge-notice">{t("historyRevoked")}</p>
        ) : (
          <>
            <div className="knowledge-answer-content" dir="auto">
              {message.answer}
            </div>
            {message.citations.length > 0 && (
              <div className="knowledge-answer-sources">
                <h3>
                  <Quote aria-hidden />
                  {t("sourceCount", { count: message.citations.length })}
                </h3>
                <div className="knowledge-source-grid">
                  {message.citations.map((citation) => (
                    <SourceCard
                      key={citation.chunkId}
                      citation={citation}
                      onOpen={() => onSource(citation)}
                    />
                  ))}
                </div>
              </div>
            )}
          </>
        )}
      </div>
    </article>
  );
}

function SourceDrawer({
  selection,
  onClose,
  queryRoot,
}: {
  selection: SourceSelection | null;
  onClose: () => void;
  queryRoot: readonly unknown[];
}) {
  const { t } = useTranslation("knowledge");
  const document = useQuery({
    queryKey: [
      ...queryRoot,
      "source",
      selection?.documentId,
      selection?.citation?.documentVersion,
    ],
    queryFn: ({ signal }) =>
      getDocument(
        selection!.documentId,
        signal,
        selection?.citation?.documentVersion,
      ),
    enabled: Boolean(selection),
    staleTime: 0,
    gcTime: 0,
    refetchOnMount: "always",
    refetchOnWindowFocus: "always",
    refetchInterval: 15_000,
    retry: false,
  });
  const [showContext, setShowContext] = useState(false);
  const citation = selection?.citation;
  const matchesVersion =
    !citation || document.data?.version === citation.documentVersion;
  // Only use the server's freshly authorized, ordinal-ordered document.
  // A missing chunk must never fall back to a neighboring passage.
  const all = document.data?.sections ?? [];
  const citedIndex = citation
    ? all.findIndex((section) => section.chunkId === citation.chunkId)
    : -1;
  const radius = showContext ? 1 : 0;
  const sections = !citation
    ? all
    : citedIndex < 0
      ? []
      : all.slice(Math.max(0, citedIndex - radius), citedIndex + radius + 1);
  return (
    <Sheet
      open={selection !== null}
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <SheetContent side="end" className="knowledge-source-drawer">
        <DialogHeader>
          <DialogTitle>{t("sourcePreview")}</DialogTitle>
          <DialogDescription>{t("sourceExplain")}</DialogDescription>
        </DialogHeader>
        <div className="knowledge-source-drawer-body">
          {document.isFetching || document.isPending ? (
            <Loading label={t("sourceLoading")} />
          ) : document.isError || document.fetchStatus === "paused" || document.data?.id !== selection?.documentId || !matchesVersion || !sections.length ? (
            <EmptyState
              icon={<LockKeyhole />}
              title={t("sourceUnavailable")}
              description={
                !matchesVersion ? t("documentVersionChanged") : undefined
              }
            />
          ) : (
            <>
              <div className="knowledge-source-document">
                <FileText />
                <div>
                  <h2>{document.data?.title}</h2>
                  <p>{document.data?.fileName}</p>
                  <small>
                    {t("version", { version: document.data?.version })}
                  </small>
                </div>
              </div>
              {document.data && <SourceReviewPanel id={document.data.id} version={document.data.version} />}
              {citation && all.length > 1 && (
                <Button
                  variant="outline"
                  type="button"
                  className="my-3 h-auto min-h-10 max-w-full whitespace-normal"
                  aria-expanded={showContext}
                  onClick={() => setShowContext((current) => !current)}
                >
                  <BookOpen aria-hidden="true" />
                  {showContext ? t("hideSourceContext") : t("showSourceContext")}
                </Button>
              )}
              {sections.some((section) => /\bOCR\b/i.test(section.section)) && (
                <p className="knowledge-muted" role="note">{t("ocrSourceNotice")}</p>
              )}
              {sections.map((section) => (
                <section
                  key={section.chunkId}
                  className="knowledge-source-section"
                  data-cited={citation?.chunkId === section.chunkId || undefined}
                >
                  <h3>
                    {citation && (
                      <strong>{section.chunkId === citation.chunkId
                        ? t("citedPassage")
                        : t("contextPassage")} · </strong>
                    )}
                    {section.pageNumber
                      ? t("page", { page: section.pageNumber })
                      : t("section", {
                          section: section.section || section.ordinal + 1,
                        })}
                  </h3>
                  <p dir="auto">{section.text}</p>
                </section>
              ))}
            </>
          )}
        </div>
      </SheetContent>
    </Sheet>
  );
}

function CollectionEditor({
  collection,
  onClose,
  onSaved,
  onDelete,
}: {
  collection?: KnowledgeCollection;
  onClose: () => void;
  onSaved: (collection: KnowledgeCollection) => Promise<void>;
  onDelete?: () => void;
}) {
  const { t } = useTranslation("knowledge");
  const [name, setName] = useState(collection?.name ?? "");
  const [description, setDescription] = useState(collection?.description ?? "");
  const [visibility, setVisibility] = useState<"private" | "tenant">(
    collection?.visibility ?? "private",
  );
  const [users, setUsers] = useState<string[]>(
    collection?.allowedUserIds ?? [],
  );
  const [pickerVersion, setPickerVersion] = useState(0);
  const save = useMutation({
    mutationFn: () => {
      const input: CollectionInput = {
        name: name.trim(),
        description: description.trim(),
        visibility,
        allowedUserIds: users,
      };
      return collection
        ? updateCollection(collection.id, {
            ...input,
            revision: collection.revision,
          })
        : createCollection(input);
    },
    onSuccess: async (saved) => {
      toast.success(t(collection ? "collectionSaved" : "collectionCreated"));
      await onSaved(saved);
    },
  });
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !save.isPending) onClose();
      }}
    >
      <DialogContent>
        <form
          onSubmit={(event) => {
            event.preventDefault();
            if (name.trim()) save.mutate();
          }}
        >
          <DialogHeader>
            <DialogTitle>
              {t(collection ? "editCollection" : "newCollection")}
            </DialogTitle>
            <DialogDescription>{t("collectionIntro")}</DialogDescription>
          </DialogHeader>
          <DialogBody className="knowledge-form-fields">
            <label htmlFor="collection-name">
              {t("collectionName")}
              <Input
                id="collection-name"
                value={name}
                onChange={(event) => setName(event.target.value)}
                required
                maxLength={160}
                placeholder={t("collectionNamePlaceholder")}
              />
            </label>
            <label htmlFor="collection-description">
              {t("collectionDescription")}
              <textarea
                id="collection-description"
                value={description}
                onChange={(event) => setDescription(event.target.value)}
                maxLength={2000}
                rows={2}
                placeholder={t("collectionDescriptionPlaceholder")}
              />
            </label>
            <label htmlFor="collection-access">
              {t("access")}
              <select
                id="collection-access"
                className="knowledge-select"
                value={visibility}
                onChange={(event) =>
                  setVisibility(event.target.value as "private" | "tenant")
                }
              >
                <option value="private">{t("private")}</option>
                <option value="tenant">{t("tenant")}</option>
              </select>
            </label>
            <p className="knowledge-field-help">
              {t(visibility === "private" ? "privateHelp" : "tenantHelp")}
            </p>
            {visibility === "private" && (
              <div
                role="group"
                aria-labelledby="collection-users-label"
                className="knowledge-share-users"
              >
                <span id="collection-users-label">{t("allowedUsers")}</span>
                <UserPicker
                  key={pickerVersion}
                  value={null}
                  onChange={(id) => {
                    if (id) {
                      setUsers((current) =>
                        current.includes(id) ? current : [...current, id],
                      );
                      setPickerVersion((current) => current + 1);
                    }
                  }}
                  placeholder={t("searchPeople")}
                  disabled={save.isPending}
                />
                <p className="knowledge-field-help">{t("allowedUsersHelp")}</p>
                {users.map((id) => (
                  <AccessMember
                    key={id}
                    id={id}
                    disabled={save.isPending}
                    onRemove={() =>
                      setUsers((current) =>
                        current.filter((item) => item !== id),
                      )
                    }
                  />
                ))}
              </div>
            )}
            {save.isError && (
              <InlineError
                text={validationMessage(save.error, t("mutationError"))}
              />
            )}
          </DialogBody>
          <DialogFooter>
            {onDelete && (
              <Button
                type="button"
                variant="ghost"
                className="sm:me-auto"
                onClick={onDelete}
                disabled={save.isPending}
              >
                <Trash2 />
                {t("deleteCollection")}
              </Button>
            )}
            <Button
              type="button"
              variant="outline"
              onClick={onClose}
              disabled={save.isPending}
            >
              {t("cancel")}
            </Button>
            <Button type="submit" disabled={save.isPending || !name.trim()}>
              {save.isPending && <Loader2 className="animate-spin" />}
              {t(collection ? "save" : "create")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function UploadDialog({
  collection,
  replacement,
  status,
  onClose,
  onSaved,
}: {
  collection: KnowledgeCollection;
  replacement?: KnowledgeDocument;
  status?: KnowledgeStatus;
  onClose: () => void;
  onSaved: () => Promise<void>;
}) {
  const { t } = useTranslation("knowledge");
  const [mode, setMode] = useState<"file" | "text">("file");
  const [title, setTitle] = useState(replacement?.title ?? "");
  const [text, setText] = useState("");
  const [file, setFile] = useState<File | null>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const [validationError, setValidationError] = useState("");
  const loadCurrentText = useMutation({
    mutationFn: () => getDocument(replacement!.id, undefined, replacement!.version),
    onSuccess: (document) => setText(document.sections.map((section) => section.text).join("\n\n")),
  });
  const replacementInput = replacement
    ? { documentId: replacement.id, expectedVersion: replacement.version }
    : undefined;
  const save = useMutation({
    mutationFn: () =>
      mode === "text"
        ? addKnowledgeText(collection.id, {
            title: title.trim(),
            text: text.trim(),
            ...replacementInput,
          })
        : uploadKnowledgeDocument(collection.id, file!, title, replacementInput),
    onSuccess: async () => {
      toast.success(t(replacement ? "documentReplaced" : "documentAdded"));
      await onSaved();
    },
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    setValidationError("");
    if (
      (mode === "text" && (!title.trim() || !text.trim())) ||
      (mode === "file" && !file)
    ) {
      setValidationError(t("required"));
      return;
    }
    if (mode === "file" && file && status) {
      if (file.size > status.maxUploadBytes) {
        setValidationError(t("fileTooLarge"));
        return;
      }
      if (
        !status.supportedFormats
          .map((format) => format.replace(/^\./, "").toLowerCase())
          .includes(file.name.split(".").at(-1)?.toLowerCase() ?? "")
      ) {
        setValidationError(t("fileUnsupported"));
        return;
      }
    }
    save.mutate();
  };
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open && !save.isPending) onClose();
      }}
    >
      <DialogContent className="knowledge-upload-dialog">
        <form onSubmit={submit}>
          <DialogHeader>
            <DialogTitle>{t(replacement ? "replaceDocument" : "addDocument")}</DialogTitle>
            <DialogDescription>{collection.name}</DialogDescription>
          </DialogHeader>
          <DialogBody className="knowledge-form-fields">
            {replacement && <p className="knowledge-field-help">{t("replaceDocumentHelp", { version: replacement.version })}</p>}
            <div
              className="knowledge-mode-switch"
              role="group"
              aria-label={t("addDocument")}
            >
              <button
                type="button"
                aria-pressed={mode === "file"}
                className={mode === "file" ? "is-active" : ""}
                disabled={save.isPending}
                onClick={() => setMode("file")}
              >
                <Upload />
                {t("upload")}
              </button>
              <button
                type="button"
                aria-pressed={mode === "text"}
                className={mode === "text" ? "is-active" : ""}
                disabled={save.isPending}
                onClick={() => setMode("text")}
              >
                <FileText />
                {t("pasteText")}
              </button>
            </div>
            <label htmlFor="document-title">
              {t("titleLabel")}
              <Input
                id="document-title"
                value={title}
                onChange={(event) => setTitle(event.target.value)}
                placeholder={t("titlePlaceholder")}
                required={mode === "text"}
                maxLength={240}
                disabled={save.isPending}
              />
            </label>
            {mode === "file" ? (
              <div className="knowledge-file-picker">
                <Upload aria-hidden />
                <Button
                  type="button"
                  variant="outline"
                  onClick={() => fileInputRef.current?.click()}
                  disabled={save.isPending}
                >
                  {t("fileLabel")}
                </Button>
                <label htmlFor="knowledge-file" className="sr-only">
                  {t("fileLabel")}
                </label>
                <span className="knowledge-file-name">
                  {file?.name ?? t("noFileChosen")}
                </span>
                <input
                  ref={fileInputRef}
                  className="hidden"
                  id="knowledge-file"
                  type="file"
                  accept={status?.supportedFormats
                    .map((format) => `.${format.replace(/^\./, "")}`)
                    .join(",")}
                  onChange={(event) => setFile(event.target.files?.[0] ?? null)}
                  disabled={save.isPending}
                />
                {status && (
                  <p>
                    {t("supportedFiles", {
                      formats: status.supportedFormats.join(", "),
                      size: Math.round(status.maxUploadBytes / 1024 / 1024),
                    })}
                  </p>
                )}
                {status?.ocr?.imagesAvailable && <p>{t("ocrUploadHint")}</p>}
              </div>
            ) : (
              <div>
                {replacement && <>
                  <Button type="button" variant="outline" onClick={() => loadCurrentText.mutate()}
                    disabled={save.isPending || loadCurrentText.isPending || Boolean(text.trim())}>
                    {loadCurrentText.isPending && <Loader2 className="animate-spin" />}{t("loadCurrentText")}
                  </Button>
                  {loadCurrentText.isError && <InlineError text={t("replacementSourceChanged")} />}
                </>}
              <label htmlFor="document-text">
                {t("textLabel")}
              </label>
                <textarea
                  id="document-text"
                  rows={9}
                  value={text}
                  onChange={(event) => setText(event.target.value)}
                  placeholder={t("textPlaceholder")}
                  required
                  disabled={save.isPending || loadCurrentText.isPending}
                />
              </div>
            )}
            {validationError && <InlineError text={validationError} />}
            {save.isError && (
              <InlineError
                text={validationMessage(save.error, t("mutationError"))}
              />
            )}
          </DialogBody>
          <DialogFooter>
            <Button
              type="button"
              variant="outline"
              onClick={onClose}
              disabled={save.isPending}
            >
              {t("cancel")}
            </Button>
            <Button
              type="submit"
              disabled={
                save.isPending ||
                (mode === "file" ? !file : !text.trim() || !title.trim())
              }
            >
              {save.isPending ? <Loader2 className="animate-spin" /> : <Plus />}
              {t(save.isPending ? "uploading" : replacement ? "replaceDocument" : "uploadAction")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function AccessMember({
  id,
  onRemove,
  disabled,
}: {
  id: string;
  onRemove: () => void;
  disabled: boolean;
}) {
  const { t } = useTranslation("knowledge");
  const { user } = useAuth();
  const person = useQuery({
    queryKey: ["knowledge-member", user?.tenant, user?.id, id],
    queryFn: () => getUserById(id),
    retry: false,
  });
  const name = person.data
    ? [person.data.firstName, person.data.lastName].filter(Boolean).join(" ") ||
      person.data.email ||
      t("unavailableUser")
    : t("unavailableUser");
  return (
    <div className="knowledge-access-member">
      <span>{name}</span>
      <Button
        type="button"
        variant="ghost"
        size="icon"
        onClick={onRemove}
        disabled={disabled}
        aria-label={t("removeMember")}
      >
        <X />
      </Button>
    </div>
  );
}
