import { DirectionProvider } from "@radix-ui/react-direction";
import { useTranslation } from "react-i18next";
import { RouterProvider } from "react-router-dom";
import { QueryClientProvider } from "@tanstack/react-query";
import { Toaster } from "sonner";
import {
  AlertCircle,
  AlertTriangle,
  CheckCircle2,
  Info,
  Loader2,
} from "lucide-react";
import { queryClient } from "@/lib/query-client";
import { AuthProvider } from "@/auth/auth-context";
import { ThemeProvider, useTheme } from "@/components/theme/theme-provider";
import { CommandPaletteProvider } from "@/components/command-palette/command-palette";
import { router } from "@/routes";

export function App() {
  const { i18n } = useTranslation("common");
  const dir = i18n.dir(i18n.resolvedLanguage ?? "en-US");
  return (
    <DirectionProvider dir={dir}>
      <ThemeProvider>
        <QueryClientProvider client={queryClient}>
          <AuthProvider>
            <CommandPaletteProvider>
              <RouterProvider router={router} />
              <GhaylToaster />
            </CommandPaletteProvider>
          </AuthProvider>
        </QueryClientProvider>
      </ThemeProvider>
    </DirectionProvider>
  );
}

/**
 * GhaylAI toaster — calm warm-paper card with per-type tone-tinted icon.
 *
 * Per-type Lucide icon, a tone-tinted disc on the left, a plain
 * `bg-card border border-border` surface that matches the rest of the
 * dos vocabulary. `theme` is sourced from the app's ThemeProvider
 * (light/dark) rather than sonner's "system" default — otherwise the
 * toast follows the OS prefers-color-scheme instead of the in-app
 * theme toggle.
 */
function GhaylToaster() {
  const { i18n } = useTranslation("common");
  const dir = i18n.dir(i18n.resolvedLanguage ?? "en-US");
  const { resolved } = useTheme();
  return (
    <Toaster
      dir={dir}
      position={dir === "rtl" ? "top-left" : "top-right"}
      closeButton
      theme={resolved}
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
