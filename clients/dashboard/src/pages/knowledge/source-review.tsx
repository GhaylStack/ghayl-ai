import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { changeSourceReview, getSourceReview, type SourceReviewAction } from "@/api/knowledge";
import { useAuth } from "@/auth/use-auth";
import { Button } from "@/components/ui/button";

export function SourceReviewPanel({ id, version }: { id: string; version: number }) {
  const { t } = useTranslation("knowledge");
  const { user } = useAuth();
  const client = useQueryClient();
  const key = ["knowledge", user?.tenant, user?.id, "source-review", id, version] as const;
  const review = useQuery({
    queryKey: key,
    queryFn: ({ signal }) => getSourceReview(id, version, signal),
    retry: false, staleTime: 0, gcTime: 0, refetchOnMount: "always",
    refetchOnWindowFocus: "always", refetchInterval: 15_000,
  });
  const change = useMutation({
    mutationFn: (action: SourceReviewAction) => changeSourceReview(id, version, action),
    onSettled: () => client.invalidateQueries({ queryKey: key, exact: true }),
  });
  if (review.isFetching || review.isPending)
    return <p role="status">{t("reviewChecking")}</p>;
  if (review.isError || review.fetchStatus === "paused" || !review.data || review.data.version !== version)
    return <p role="status">{t("reviewUnavailable")}</p>;
  const { status, isOwner, isDirectActor } = review.data;
  const actions: SourceReviewAction[] = [];
  if (isDirectActor && isOwner && user?.permissions.includes("Permissions.Knowledge.Manage")) {
    if (status === "unsubmitted") actions.push("submit");
    if (status === "pending" || status === "approved") actions.push("withdraw");
  } else if (isDirectActor && !isOwner && user?.permissions.includes("Permissions.Knowledge.ReviewSource")) {
    if (status === "pending") actions.push("approve", "reject");
    if (status === "approved") actions.push("revoke");
  }
  return (
    <section aria-label={t("reviewHeading")}>
      <p role="status">{t(`reviewStatus_${status}`)}</p>
      {actions.map(action => (
        <Button key={action} type="button" variant="outline" size="sm"
          disabled={change.isPending} onClick={() => change.mutate(action)}>
          {t(`reviewAction_${action}`)}
        </Button>
      ))}
      {change.isError && <p role="alert">{t("reviewFailed")}</p>}
    </section>
  );
}
