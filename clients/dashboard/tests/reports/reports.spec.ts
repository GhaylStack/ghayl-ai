import { expect, test } from "@playwright/test";
import { mockJsonResponse } from "../helpers/api-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";

const base = "**/api/v1/reports";
const billing = { id: "billing", name: "Billing and usage", description: "Monthly usage", columns: [{key:"amount",label:"Amount",type:"number"}],
  formats: ["csv","pdf","xlsx","print"], filters:["from","to"], maxPreviewSize:25, maxExportRows:2000, permissions:["Permissions.Billing.View"] };
test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
  await mockJsonResponse(page, "**/api/v1/identity/permissions", ["Permissions.Reporting.View","Permissions.Reporting.Export"]);
  await mockJsonResponse(page, base, [billing]);
  await mockJsonResponse(page, base + "/billing/preview", { rows:[[25]], totalCount:1, totals:[{label:"USD",value:25}] });
});

test("catalog search, applied dates and downloaded CSV use the same selection", async ({ page }) => {
  await page.goto("/reports?culture=en-US");
  await page.getByPlaceholder("Find a report").fill("missing");
  await expect(page.getByText("No matching reports are available.")).toBeVisible();
  await page.getByPlaceholder("Find a report").fill("usage");
  await page.getByRole("button",{name:billing.name}).click();
  await expect(page.getByText("USD 25")).toBeVisible();
  await page.getByLabel("From",{exact:true}).fill("2031-01-01");
  await expect(page.getByRole("button",{name:"Download CSV"})).toBeDisabled();
  const preview = page.waitForRequest(r=>r.url().endsWith("/billing/preview"));
  await page.getByRole("button",{name:"Preview",exact:true}).click();
  expect((await preview).postDataJSON()).toEqual({from:"2031-01-01",page:1,pageSize:25});
  await page.route(base+"/billing/export/csv",route=>route.fulfill({contentType:"text/csv",body:"Amount\r\n25"}));
  const exportRequest=page.waitForRequest(r=>r.url().endsWith("/export/csv"));
  const file=page.waitForEvent("download");
  await page.getByRole("button",{name:"Download CSV"}).click();
  expect((await exportRequest).postDataJSON()).toEqual({from:"2031-01-01"});
  expect((await file).suggestedFilename()).toBe("billing.csv");
});

test("Arabic dark shell displays an empty preview without export privileges", async ({ page }) => {
  await page.addInitScript(()=>localStorage.setItem("GhaylAI.theme","dark"));
  await mockJsonResponse(page, "**/api/v1/identity/permissions", ["Permissions.Reporting.View"]);
  await mockJsonResponse(page, base+"/billing/preview", {rows:[],totalCount:0,totals:[]});
  await page.goto("/reports?culture=ar-OM");
  await expect(page.locator("html")).toHaveAttribute("dir","rtl");
  await expect(page.locator("html")).toHaveClass(/dark/);
  await expect(page.getByRole("heading",{name:"مركز التقارير"})).toBeVisible();
  await page.getByRole("button",{name:billing.name}).click();
  await expect(page.locator("section").getByText("0",{exact:false}).first()).toBeVisible();
  await expect(page.getByRole("button",{name:/PDF/})).toHaveCount(0);
});

test("Portuguese light shell surfaces a rejected preview", async ({ page }) => {
  await page.addInitScript(()=>localStorage.setItem("GhaylAI.theme","light"));
  await page.route(base+"/billing/preview",route=>route.fulfill({status:403,contentType:"application/json",body:JSON.stringify({detail:"Access changed"})}));
  await page.goto("/reports?culture=pt-BR");
  await page.getByRole("button",{name:billing.name}).click();
  await expect(page.getByRole("button",{name:/PDF/})).toHaveCount(0);
  await expect(page.locator("html")).toHaveAttribute("lang","pt-BR");
  await expect(page.getByText(/Access changed|403|negado/i).last()).toBeVisible();
});
