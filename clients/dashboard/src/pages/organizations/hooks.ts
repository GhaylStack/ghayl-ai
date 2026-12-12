import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { toast } from "sonner";
import { readOrganization, writeOrganization } from "@/api/organizations";
import { useAuth } from "@/auth/use-auth";
import { describe } from "@/lib/list-helpers";

export function useOrganizations<T>(path: string, enabled = true) {
  const { user } = useAuth();
  return useQuery({
    queryKey: ["organizations", user?.tenant, user?.id, path],
    queryFn: () => readOrganization<T>(path),
    enabled: enabled && !!user?.permissions.includes("Permissions.Organizations.View"),
    retry: false,
  });
}

export function useOrganizationWrite() {
  const client = useQueryClient();
  const { t } = useTranslation("organizations");
  return useMutation({
    mutationFn: writeOrganization,
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: ["organizations"] });
      toast.success(t("saved"));
    },
    onError: (error) => toast.error(describe(error)),
  });
}
