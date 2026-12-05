import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { readWorkflow, writeWorkflow } from "@/api/workflows";

export function useWorkflow<T>(path: string) {
  return useQuery({ queryKey: ["workflows", path], queryFn: () => readWorkflow<T>(path) });
}
export function useWorkflowWrite() {
  const client = useQueryClient();
  return useMutation({ mutationFn: writeWorkflow, onSuccess: () => client.invalidateQueries({ queryKey: ["workflows"] }) });
}
