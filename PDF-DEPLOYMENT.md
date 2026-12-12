# Printing invoices and reports

## دليل النشر

يستخدم غَيْل Chromium عبر Playwright. الطباعة المحلية هي الإعداد الافتراضي. على Linux شغّل المتصفح بحساب عادي مع العزل. إذا كانت بيئة التطبيق لا تسمح بذلك، يمكنك تجربة خدمة الطباعة الخاصة أدناه على جهاز Linux منفصل. لا يلزم تثبيت المتصفح داخل مهمة Fargate عند استخدام هذا الخيار. لم نختبر نشرًا فعليًا على AWS بعد.

تغادر بيانات الفاتورة أو التقرير خادم التطبيق عند تفعيل الخدمة. استضفها داخل شبكة المؤسسة، واسمح بالاتصال من التطبيق فقط. اختبر فاتورة وتقريرًا بالعربية والإنجليزية قبل اعتماد النشر، وراجع قيود الإصدار وإعدادات الأمان والنسخ الاحتياطي.

## Local mode

Leave both worker settings unset. Install the Chromium build pinned by the project's Playwright driver. On Linux use a non-root runtime account with Chromium sandbox support. The existing Compose profile is for local rendering.

## Private worker mode (experimental)

Use a dedicated Linux host that permits sandboxed Chromium, for example a private VM reachable from the API tasks. No public listener is needed. This repository does not provision the VM, certificate or network rules. Keep the worker and API on the same revision.

1. Build with the .NET 11 SDK from the repository root. Install OS packages with administrative privileges during provisioning. Install the browser as the worker account so its cache is readable at runtime.

   ```sh
   dotnet build src/Host/GhaylAI.PdfWorker -c Release
   cd src/Host/GhaylAI.PdfWorker/bin/Release/net11.0
   pwsh ./playwright.ps1 install-deps chromium
   pwsh ./playwright.ps1 install chromium
   ```

2. Restrict inbound TCP 8443 to the API service. Use a DNS name matching a certificate trusted by the API. Configure Kestrel directly with HTTPS. Inject a fresh random 64-character hex value from a secret store as PdfWorker__Token. Do not log document bodies or authorization headers. Set these worker variables and run as an unprivileged service account.

   ```sh
   export ASPNETCORE_URLS=https://0.0.0.0:8443
   export Kestrel__Certificates__Default__Path=/etc/ghayl/tls.crt
   export Kestrel__Certificates__Default__KeyPath=/etc/ghayl/tls.key
   dotnet GhaylAI.PdfWorker.dll
   ```

3. On the API set Reporting__PdfWorkerUrl to https://print.internal.example:8443/pdf using your own hostname. Inject the same secret as Reporting__PdfWorkerToken. For ECS use the task secret reference. Restart the API. An unavailable worker fails the print request without silently sending data elsewhere.
4. Verify a real invoice and a multi-page report from the deployed API. Check Arabic shaping, amounts, page numbering and isolation between organizations. The worker accepts HTML up to 16 MiB, two concurrent renders and a 60-second rendering deadline. The API still enforces its output limit. Monitor service errors and memory on the worker host.
5. To roll back, remove both API settings and restart on a local-print capable host. On a restricted host PDF will remain unavailable without the worker.

## Production sign-off

Record the tested revision, environment and operator. Check the release limitations and security policy, production credentials, tenant permissions, storage access, database migration and restore, TLS renewal and private incident contact. Repeat the print checks after updating Chromium. Never send customer documents to a public conversion service.
