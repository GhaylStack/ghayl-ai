import { useEffect, useState } from "react";
import { getFileContent } from "@/api/files";

export function usePrivateFilePreview(fileAssetId: string | null) {
  const [attempt, setAttempt] = useState(0);
  const [loaded, setLoaded] = useState<{
    id: string;
    attempt: number;
    url?: string;
    error?: unknown;
  }>();

  useEffect(() => {
    if (!fileAssetId) return;
    const abort = new AbortController();
    let url: string | undefined;
    getFileContent(fileAssetId, true, abort.signal).then(
      (blob) => {
        if (abort.signal.aborted) return;
        url = URL.createObjectURL(blob);
        setLoaded({ id: fileAssetId, attempt, url });
      },
      (error: unknown) => {
        if (!abort.signal.aborted) setLoaded({ id: fileAssetId, attempt, error });
      },
    );

    return () => {
      abort.abort();
      if (url) URL.revokeObjectURL(url);
    };
  }, [fileAssetId, attempt]);

  const current = loaded && loaded.id === fileAssetId && loaded.attempt === attempt ? loaded : undefined;
  return { url: current?.url, error: current?.error, retry: () => setAttempt((value) => value + 1) };
}
