import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useSearchParams } from "react-router-dom";
import { AlertCircle, ArrowRight, CheckCircle2, Loader2 } from "lucide-react";
import { AuthShell } from "@/components/auth/auth-shell";
import { Button } from "@/components/ui/button";
import { confirmEmail } from "@/api/users";
import { ApiRequestError } from "@/lib/api-client";

type Status =
  | { kind: "loading" }
  | { kind: "success"; message: string }
  | { kind: "error"; message: string };

/**
 * Confirm-email landing — admin variant.
 *
 * Same shape as the dashboard's: auto-fire GET on mount, surface stable
 * success or failure state with recovery affordances. Uses the unified
 * centered-card auth shell so the page reads as part of the same surface
 * as the login and other auth pages.
 */
export function ConfirmEmailPage() {
  const { t } = useTranslation("auth");
  const [params] = useSearchParams();
  const userId = params.get("userId") ?? "";
  const code = params.get("code") ?? "";
  const tenant = params.get("tenant") ?? "";
  const malformed = !userId || !code || !tenant;

  const [fetchStatus, setStatus] = useState<Status>({ kind: "loading" });
  // A malformed link never fires the request — its error state is derived.
  const status: Status = malformed
    ? { kind: "error", message: t("confirm.malformed") }
    : fetchStatus;

  useEffect(() => {
    if (malformed) return;
    let cancelled = false;
    void confirmEmail({ userId, code, tenant })
      .then((message) => {
        if (cancelled) return;
        setStatus({
          kind: "success",
          message:
            typeof message === "string" && message.length > 0
              ? message
              : t("confirm.successFallback"),
        });
      })
      .catch((err: unknown) => {
        if (cancelled) return;
        const detail =
          err instanceof ApiRequestError
            ? err.problem?.detail ?? err.problem?.title ?? err.message
            : (err as Error).message;
        setStatus({ kind: "error", message: detail });
      });
    return () => {
      cancelled = true;
    };
  }, [userId, code, tenant, malformed, t]);

  return (
    <AuthShell
      tagline={t("tagline.starterKit")} showBuildLabel={false} showSecurity={false}
      footer={<>
        <Link
          to="/login"
          className="text-[12.5px] text-[var(--color-muted-foreground)] underline-offset-4 hover:text-[var(--color-foreground)] hover:underline"
        >
          {t("confirm.backLink")}
        </Link>
      </>}
    >
      {status.kind === "loading" && (
        <div className="space-y-5 text-center">
          <div className="grid place-items-center">
            <span
              aria-hidden
              className="grid size-14 place-items-center rounded-2xl bg-[var(--color-muted)] text-[var(--color-muted-foreground)]"
            >
              <Loader2 className="size-6 animate-spin" />
            </span>
          </div>
          <div>
            <h1 className="mb-1.5 font-display text-[22px] font-semibold tracking-tight text-[var(--color-foreground)]">
              {t("confirm.verifyingTitleLead")}{" "}
              <span className="text-[var(--color-primary)]">{t("confirm.verifyingTitleAccent")}</span>
            </h1>
            <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">
              {t("confirm.verifyingBody")}
            </p>
          </div>
        </div>
      )}

      {status.kind === "success" && (
        <div className="ghayl-enter space-y-5 text-center">
          <div className="grid place-items-center">
            <span
              aria-hidden
              className="grid size-14 place-items-center rounded-2xl bg-[oklch(from_var(--color-success)_l_c_h_/_0.10)] text-[var(--color-success)]"
            >
              <CheckCircle2 className="size-6" />
            </span>
          </div>
          <div>
            <h1 className="mb-1.5 font-display text-[22px] font-semibold tracking-tight text-[var(--color-foreground)]">
              {t("confirm.successTitleLead")}{" "}
              <span className="text-[var(--color-primary)]">{t("confirm.successTitleAccent")}</span>
            </h1>
            <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">
              {status.message}
            </p>
          </div>
          <Link to="/login" className="block">
            <Button type="button" className="group h-11 w-full text-[14px] font-semibold">
              <span>{t("confirm.continueSignIn")}</span>
              <ArrowRight className="size-[14px] opacity-60 transition-all duration-200 group-hover:translate-x-0.5 rtl:group-hover:-translate-x-0.5 group-hover:opacity-100 rtl:-scale-x-100" />
            </Button>
          </Link>
        </div>
      )}

      {status.kind === "error" && (
        <div className="ghayl-enter space-y-5 text-center">
          <div className="grid place-items-center">
            <span
              aria-hidden
              className="grid size-14 place-items-center rounded-2xl bg-[oklch(from_var(--color-destructive)_l_c_h_/_0.10)] text-[var(--color-destructive)]"
            >
              <AlertCircle className="size-6" />
            </span>
          </div>
          <div>
            <h1 className="mb-1.5 font-display text-[22px] font-semibold tracking-tight text-[var(--color-foreground)]">
              {t("confirm.errorTitleLead")}{" "}
              <span className="text-[var(--color-primary)]">{t("confirm.errorTitleAccent")}</span>{" "}
              {t("confirm.errorTitleTrail")}
            </h1>
            <p className="text-[13px] leading-relaxed text-[var(--color-muted-foreground)]">
              {status.message}
            </p>
            <p className="mt-2 text-[12px] leading-relaxed text-[var(--color-muted-foreground)]">
              {t("confirm.errorHint")}
            </p>
          </div>
          <div className="flex items-center justify-center gap-2 pt-1">
            <Link to="/login">
              <Button type="button" variant="outline">
                {t("confirm.backToSignIn")}
              </Button>
            </Link>
            <Link to="/forgot-password">
              <Button type="button" variant="ghost">
                {t("confirm.resetInstead")}
              </Button>
            </Link>
          </div>
        </div>
      )}
    </AuthShell>
  );
}
