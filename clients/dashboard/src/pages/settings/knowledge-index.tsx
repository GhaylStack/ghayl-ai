import { useMutation, useQuery } from "@tanstack/react-query";
import { Database } from "lucide-react";
import { useTranslation } from "react-i18next";
import { useAuth } from "@/auth/use-auth";
import { Button } from "@/components/ui/button";
import {
  Dialog, DialogClose, DialogContent, DialogDescription, DialogFooter,
  DialogHeader, DialogTitle, DialogTrigger,
} from "@/components/ui/dialog";
import { apiFetch, ApiRequestError } from "@/lib/api-client";
import { SettingsSection } from "./settings-layout";

type Profile = { artifactSha256: string; dimensions: number };
type Status = {
  activeGenerationId: string | null;
  currentChunks: number;
  configuredProfiles: (Profile & { slot: "primary" | "candidate" })[];
  generations: (Profile & {
    id: string;
    previouslyActive: boolean;
    profileConfigured: boolean;
    indexedChunks: number;
  })[];
};
type Action =
  | { kind: "stage"; profile: Status["configuredProfiles"][number] }
  | { kind: "advance" | "remove"; id: string }
  | { kind: "activate" | "rollback"; id: string; expectedActiveGenerationId: string | null };

const indexUrl = "/api/v1/knowledge/index";

function apply(action: Action) {
  const base = indexUrl + "/generations";
  const options = { replayAfterRefresh: false, timeoutMs: 120_000, redirect: "error" as const };
  if (action.kind === "stage") {
    const { slot, artifactSha256, dimensions } = action.profile;
    return apiFetch(base, {
      ...options,
      method: "POST",
      body: JSON.stringify({ profile: slot, expectedArtifactSha256: artifactSha256, expectedDimensions: dimensions }),
    });
  }
  const target = base + "/" + encodeURIComponent(action.id);
  if (action.kind === "remove") return apiFetch(target, { ...options, method: "DELETE" });
  return apiFetch(target + "/" + action.kind, {
    ...options,
    method: "POST",
    body: "expectedActiveGenerationId" in action
      ? JSON.stringify({ expectedActiveGenerationId: action.expectedActiveGenerationId })
      : undefined,
  });
}

export function KnowledgeIndexSettings() {
  const { user, permissionsHydrated, impersonation } = useAuth();
  const { t } = useTranslation("settings");
  if (!permissionsHydrated) return <p role="status">{t("index.loading")}</p>;
  if (!user?.tenant || !user.permissions.includes("Permissions.Knowledge.ManageIndex")) {
    return <p role="alert">{t("index.denied")}</p>;
  }
  const scope = [user.tenant, user.id, impersonation?.actorTenant, impersonation?.actorUserId];
  return <IndexPanel key={JSON.stringify(scope)} scope={scope} />;
}

function IndexPanel({ scope }: { scope: (string | undefined)[] }) {
  const { t } = useTranslation("settings");
  const status = useQuery({
    queryKey: ["knowledge-index", ...scope],
    queryFn: ({ signal }) => apiFetch<Status>(indexUrl + "/", { signal, cache: "no-store" }),
    retry: false,
    gcTime: 0,
    staleTime: 0,
    refetchOnWindowFocus: false,
    networkMode: "always",
  });
  const action = useMutation({
    mutationFn: apply,
    retry: false,
    // Never queue an operator decision for replay when connectivity returns.
    networkMode: "always",
    onSettled: async () => { await status.refetch(); },
  });
  const busy = status.isFetching || action.isPending;
  const error = status.error ?? action.error;
  const code = error instanceof ApiRequestError ? error.status : undefined;
  const data = status.isError || code === 403 ? undefined : status.data;
  const canStage = data && data.generations.length < 3 && data.generations.every(g => g.previouslyActive);
  const fingerprint = (profile: Profile) => (
    <p className="text-xs text-[var(--color-muted-foreground)]">
      {t("index.dimensions", { value: profile.dimensions })} · <bdi dir="ltr" className="break-all">{t("index.fingerprint", { hash: profile.artifactSha256 })}</bdi>
    </p>
  );

  return (
    <SettingsSection title={t("index.title")} icon={Database} description={t("index.description")}>
      <div className="space-y-4 text-sm">
        <Button variant="outline" disabled={busy} onClick={() => {
          action.reset();
          void status.refetch();
        }}>{t("index.refresh")}</Button>
        <p role="status">{action.isPending ? t("index.working") : status.isFetching ? t("index.loading")
          : action.isSuccess ? t("index.done") : null}</p>
        {error && <p role="alert">{code === 403 ? t("index.denied") : code === 409 ? t("index.conflict")
          : status.isError ? t("index.unavailable") : t("index.uncertain")}</p>}
        {data && <>
          <p>{t("index.chunks", { value: data.currentChunks })}</p>
          {!data.activeGenerationId && <p>{t("index.noActive")}</p>}
          <h3 className="font-semibold">{t("index.profiles")}</h3>
          {!data.configuredProfiles.length && <p>{t("index.noProfiles")}</p>}
          {data.configuredProfiles.map(profile => (
            <div key={profile.slot} className="space-y-2">
              <Button disabled={busy || !canStage} onClick={() => action.mutate({ kind: "stage", profile })}>
                {profile.slot === "primary" ? t("index.primary") : t("index.candidate")}
              </Button>
              {fingerprint(profile)}
            </div>
          ))}
          {!canStage && <p>{t("index.stageLimit")}</p>}
          {data.generations.map(g => {
            const active = g.id === data.activeGenerationId;
            const complete = g.indexedChunks === data.currentChunks;
            const id = <bdi dir="ltr" className="break-all font-mono">{g.id}</bdi>;
            return (
              <section key={g.id} className="space-y-3 rounded-lg border border-[var(--color-border)] p-4">
                <h3 className="font-semibold">
                  {active ? t("index.active") : g.previouslyActive ? t("index.retained") : t("index.staged")} {id}
                </h3>
                {fingerprint(g)}
                <p>{t("index.progress", { indexed: g.indexedChunks, total: data.currentChunks })}</p>
                {!g.profileConfigured && <p>{t("index.missing")}</p>}
                <div className="flex flex-wrap gap-2">
                  <Button disabled={busy || complete || !g.profileConfigured}
                    onClick={() => action.mutate({ kind: "advance", id: g.id })}>{t("index.advance")}</Button>
                  {!active && <>
                    <Button disabled={busy || !complete || !g.profileConfigured}
                      onClick={() => action.mutate({
                        kind: g.previouslyActive ? "rollback" : "activate",
                        id: g.id,
                        expectedActiveGenerationId: data.activeGenerationId ?? null,
                      })}>{g.previouslyActive ? t("index.rollback") : t("index.activate")}</Button>
                    <Dialog>
                      <DialogTrigger asChild><Button variant="outline" disabled={busy}>{t("index.remove")}</Button></DialogTrigger>
                      <DialogContent>
                        <DialogHeader>
                          <DialogTitle>{t("index.confirm")}</DialogTitle>
                          <DialogDescription>{t("index.consequence")} {id}</DialogDescription>
                        </DialogHeader>
                        <DialogFooter>
                          <DialogClose asChild><Button variant="outline">{t("index.cancel")}</Button></DialogClose>
                          <DialogClose asChild>
                            <Button variant="destructive" disabled={busy}
                              onClick={() => action.mutate({ kind: "remove", id: g.id })}>{t("index.remove")}</Button>
                          </DialogClose>
                        </DialogFooter>
                      </DialogContent>
                    </Dialog>
                  </>}
                </div>
              </section>
            );
          })}
        </>}
      </div>
    </SettingsSection>
  );
}
