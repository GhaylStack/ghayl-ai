import { useEffect, useMemo, useState } from "react";
import { getFileContent } from "@/api/files";
import { useAuth } from "@/auth/use-auth";

export function usePrivateFilePreview(fileAssetId: string | null) {
  const { user, impersonation } = useAuth();
  const [attempt, setAttempt] = useState(0);
  const subject = user?.tenant && user.id
    ? JSON.stringify([user.tenant, user.id, impersonation?.actorTenant, impersonation?.actorUserId])
    : null;
  // A new request identity prevents reusing a revoked blob when a tile reopens
  // or when the same asset ID is encountered in a different signed-in session.
  const request = useMemo(
    () => ({ fileAssetId, subject, attempt }),
    [fileAssetId, subject, attempt],
  );
  const [loaded, setLoaded] = useState<{
    request: typeof request;
    url?: string;
    error?: unknown;
  }>();

  useEffect(() => {
    if (!request.fileAssetId || !request.subject) return;
    const abort = new AbortController();
    let url: string | undefined;
    getFileContent(request.fileAssetId, true, abort.signal).then(
      (blob) => {
        if (abort.signal.aborted) return;
        url = URL.createObjectURL(blob);
        setLoaded({ request, url });
      },
      (error: unknown) => {
        if (!abort.signal.aborted) setLoaded({ request, error });
      },
    );

    return () => {
      abort.abort();
      if (url) URL.revokeObjectURL(url);
    };
  }, [request]);

  const current = loaded?.request === request ? loaded : undefined;
  return { url: current?.url, error: current?.error, retry: () => setAttempt((value) => value + 1) };
}
