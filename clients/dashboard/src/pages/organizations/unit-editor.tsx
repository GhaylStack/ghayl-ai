import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { Unit, UnitType } from "@/api/organizations";
import { Combobox, Field } from "@/components/list";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Dialog, DialogContent, DialogBody, DialogHeader, DialogTitle, DialogFooter } from "@/components/ui/dialog";
import { useOrganizationWrite } from "./hooks";

export type Editor = { mode: "unit" | "type" | "move"; unit?: Unit; type?: UnitType; parentId?: string };

export function UnitEditor({ editor, types, tree, close }: {
  editor: Editor; types: UnitType[]; tree: Unit[]; close: () => void;
}) {
  const { t, i18n } = useTranslation("organizations");
  const { unit, type, mode } = editor;
  const [typeId, setType] = useState<string | null>(unit?.typeId ?? types[0]?.id ?? null);
  const [parentId, setParent] = useState<string | null>(unit?.parentId ?? editor.parentId ?? null);
  const write = useOrganizationWrite();
  const label = (item: UnitType) => i18n.language.startsWith("ar") && item.arabicName || item.name;
  // Exclude the moving subtree from the chooser, including when its current parent is hidden.
  const excluded = new Set<string>();
  if (mode === "move" && unit) {
    const children = new Map<string, string[]>();
    for (const node of tree) if (node.parentId) {
      const siblings = children.get(node.parentId) ?? [];
      siblings.push(node.id);
      children.set(node.parentId, siblings);
    }
    const pending = [unit.id];
    while (pending.length) {
      const id = pending.pop()!;
      if (excluded.has(id)) continue;
      excluded.add(id);
      pending.push(...(children.get(id) ?? []));
    }
  }
  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const fields = { name: String(data.get("name") ?? "").trim(), arabicName: data.get("arabicName") || null };
    if (mode === "type") {
      write.mutate({ path: "types", body: { ...fields, id: type?.id ?? null } }, { onSuccess: close });
    } else if (mode === "move" && unit) {
      write.mutate({ path: `units/${unit.id}/parent`, method: "PUT", body: { id: unit.id, parentId } }, { onSuccess: close });
    } else {
      write.mutate({ path: unit ? `units/${unit.id}` : "units", method: unit ? "PUT" : "POST",
        body: { ...fields, id: unit?.id, parentId, typeId, code: data.get("code"), description: data.get("description") || null,
          sortOrder: Number(data.get("sortOrder") ?? 0) } }, { onSuccess: close });
    }
  }
  const title = mode === "move" ? t("move") : unit || type ? t("edit") : mode === "type" ? t("newType") : t("newUnit");
  return <Dialog open onOpenChange={(open) => { if (!open) close(); }}>
    <DialogContent aria-describedby={undefined}><form onSubmit={submit}>
      <DialogHeader><DialogTitle>{title}</DialogTitle></DialogHeader>
      <DialogBody className="grid gap-4">
        {mode !== "move" && <>
          <Field id="org-name" label={t("name")} required><Input id="org-name" name="name" required maxLength={160} defaultValue={unit?.name ?? type?.name} /></Field>
          <Field id="org-ar" label={t("arabicName")}><Input id="org-ar" name="arabicName" dir="rtl" maxLength={160} defaultValue={unit?.arabicName ?? type?.arabicName ?? ""} /></Field>
        </>}
        {mode === "unit" && <>
          <Field id="org-code" label={t("code")} required><Input id="org-code" name="code" required maxLength={64} defaultValue={unit?.code} /></Field>
          <Combobox label={t("type")} value={typeId} onChange={setType} options={types.map(x => ({ value: x.id, label: label(x) }))} />
          <Field id="org-desc" label={t("description")}><Input id="org-desc" name="description" maxLength={2000} defaultValue={unit?.description ?? ""} /></Field>
          <Field id="org-sort" label={t("sort")}><Input id="org-sort" name="sortOrder" type="number" defaultValue={unit?.sortOrder ?? 0} /></Field>
        </>}
        {mode === "move" && <Combobox label={t("parent")} value={parentId} onChange={setParent}
          emptyOptionLabel={t("root")} searchable options={tree.filter(x => x.isActive && !excluded.has(x.id)).map(x => ({ value: x.id, label: label(x) }))} />}
      </DialogBody>
      <DialogFooter><Button type="button" variant="outline" onClick={close}>{t("cancel")}</Button>
        <Button type="submit" disabled={write.isPending || (mode === "unit" && !typeId)}>{t("save")}</Button></DialogFooter>
    </form></DialogContent>
  </Dialog>;
}
