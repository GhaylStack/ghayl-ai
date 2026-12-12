import { DirectionProvider } from "@radix-ui/react-direction";
import { Suspense } from "react";
import { RouterProvider } from "react-router-dom";
import { QueryClientProvider } from "@tanstack/react-query";
import { Toaster } from "sonner";
import { useTranslation } from "react-i18next";
import { AlertCircle, AlertTriangle, CheckCircle2, Info, Loader2 } from "lucide-react";
import { queryClient } from "@/lib/query-client";
import { AuthProvider } from "@/auth/auth-context";
import { RealtimeProvider } from "@/realtime/realtime-context";
import { ThemeProvider, useTheme } from "@/components/theme/theme-provider";
import { router } from "@/routes";

export function App() {
  const { t, i18n } = useTranslation("common");
  const dir = i18n.dir(i18n.resolvedLanguage ?? "en-US");
  return (
    <DirectionProvider dir={dir}>
      <ThemeProvider>
        <QueryClientProvider client={queryClient}>
          <AuthProvider>
            <RealtimeProvider>
              {/* Top-level boundary so the public lazy routes (login, password
                  reset, confirm-email) have a Suspense ancestor on cold chunk
                  fetch — the protected routes also have AppShell's own. */}
              <Suspense
                fallback={
                  <div
                    role="status"
                    aria-label={t("loading.label")}
                    className="grid min-h-dvh place-items-center bg-[var(--color-background)]"
                  />
                }
              >
                <RouterProvider router={router} />
              </Suspense>
            </RealtimeProvider>
            <GhaylToaster />
          </AuthProvider>
        </QueryClientProvider>
      </ThemeProvider>
    </DirectionProvider>
  );
}

/**
 * Console toaster — a refined card with a per-type tone (left accent stripe +
 * tinted icon chip), display-face title, and a body description lifted toward
 * the foreground so it stays readable on the near-black dark surface. Theme is
 * sourced from the in-app ThemeProvider (not sonner's "system") so the toast
 * tracks the console's own light/dark toggle, not the OS preference. All
 * surface styling lives in globals.css under the `.ghayl-toast` selectors.
 */
function GhaylToaster() {
  const { i18n } = useTranslation("common");
  const dir = i18n.dir(i18n.resolvedLanguage ?? "en-US");
  const { theme } = useTheme();
  return (
    <Toaster
      dir={dir}
      position={dir === "rtl" ? "top-left" : "top-right"}
      closeButton
      theme={theme}
      gap={10}
      expand
      visibleToasts={4}
      icons={{
        success: <CheckCircle2 className="ghayl-toast-glyph" strokeWidth={2.25} />,
        error: <AlertCircle className="ghayl-toast-glyph" strokeWidth={2.25} />,
        warning: <AlertTriangle className="ghayl-toast-glyph" strokeWidth={2.25} />,
        info: <Info className="ghayl-toast-glyph" strokeWidth={2.25} />,
        loading: <Loader2 className="ghayl-toast-glyph ghayl-toast-glyph-spin" strokeWidth={2.25} />,
      }}
      toastOptions={{
        duration: 4200,
        classNames: {
          toast: "ghayl-toast",
          title: "ghayl-toast-title",
          description: "ghayl-toast-description",
          closeButton: "ghayl-toast-close",
          actionButton: "ghayl-toast-action",
          cancelButton: "ghayl-toast-cancel",
        },
      }}
    />
  );
}
