import { apiFetch } from "@/lib/api-client";

export type ReportFormat = "pdf" | "xlsx" | "csv" | "print";
export type Parameters = { from?: string; to?: string; status?: string; priority?: string; unitId?: string; page?: number; pageSize?: number };
export type Definition = { id: string; name: string; description: string; columns: { key: string; label: string; type: string }[];
  formats: ReportFormat[]; filters: string[]; maxPreviewSize: number; maxExportRows: number; permissions: string[] };
export type Result = { rows: (string | number | boolean | null)[][]; totalCount: number; totals: { label: string; value: number }[] };
export const listReports = () => apiFetch<Definition[]>("/api/v1/reports");
export const listUnits = (id: string) => apiFetch<{ id: string; name: string }[]>("/api/v1/reports/"+encodeURIComponent(id)+"/units");
export const preview = (id: string, parameters: Parameters, signal?: AbortSignal) =>
  apiFetch<Result>("/api/v1/reports/"+encodeURIComponent(id)+"/preview", { method:"POST", body: JSON.stringify(parameters), signal });
export const exportReport = ({ id, format, parameters }: { id: string; format: ReportFormat; parameters: Parameters }) =>
  apiFetch<Blob>("/api/v1/reports/"+encodeURIComponent(id)+"/export/"+format,
    { method:"POST", body: JSON.stringify(parameters), responseType:"blob", timeoutMs:310000 });
