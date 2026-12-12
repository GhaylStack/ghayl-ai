# Developing Ghayl AI

[Local setup](START-HERE.en.md) · [التشغيل المحلي](START-HERE.md) · [Release scope](docs/release-scope.md)

This repository contains the Ghayl AI application. For project generation, see [GhaylStack](https://github.com/GhaylStack/ghaylstack). For a full local run, follow the Linux x86-64 setup guide above, including PostgreSQL and the model services.

يحتوي هذا المستودع على تطبيق غيل AI. اتبع دليل التشغيل المحلي أعلاه لإعداد قاعدة البيانات والنماذج على لينكس. لإنشاء مشروع جديد راجع مستودع غيل ستاك.

## API and tests

From the repository root in Bash, use the SDK selected by `global.json` and the same projects as [backend CI](.github/workflows/backend.yml).

```bash
for project in src/Host/GhaylAI.Api/GhaylAI.Api.csproj src/Tests/{Knowledge,Automation}.Tests/*.csproj; do
  dotnet restore "$project" --locked-mode --configfile NuGet.Config || exit 1
  dotnet build "$project" -c Release --no-restore || exit 1
  if [[ "$project" == src/Tests/* ]]; then
    dotnet test "$project" -c Release --no-build || exit 1
  fi
done
```

Check the skipped tests in the output. These checks alone do not establish live model accuracy.

## Dashboard

Use Node.js 24 and npm. The [dashboard CI](.github/workflows/frontend.yml) exercises sample API responses.

```bash
cd clients/dashboard
npm ci
npm run build
npm run lint
npx --no-install playwright install chromium --only-shell
npx --no-install playwright test tests/knowledge tests/automation --project=chromium --workers=1
```

## Development notes

The API uses independent tenant and permission checks. DbMigrator owns migrations and seeding. Keep module references behind Contracts. Use synthetic data when reproducing issues and check tenant boundaries before submitting a change.

AppHost uses the HTTPS launch profile for both React API proxies. Read the allocated RustFS and Mailpit endpoints in Aspire. To enable pgAdmin on port 5050 for a local Development run, set `DevelopmentTools__PgAdmin=true`. Valkey runs by default. Both administration tools are off by default and excluded in Production and publish mode. To start the optional RedisInsight UI on port 5540, set the AppHost environment variable `DevelopmentTools__RedisInsight=true` after reviewing its terms. If those ports are occupied, map just the host ports in your local AppHost, leaving the resource target ports unchanged.

## Testing the delivered database image

Set `GN_TEST_POSTGRES_IMAGE` as described in the database guide to test the local build. The default test image is postgres:18.7-alpine.

For native PDF rendering, install the matching Chromium locally with the Playwright script in the built API output. To isolate the browser, set `PLAYWRIGHT_BROWSERS_PATH` to the same dedicated absolute directory when installing it and when running the API or tests. Use `PLAYWRIGHT_SKIP_BROWSER_GC=1` if your machine also has Playwright browsers for other projects.

## Troubleshooting

Check Docker Linux mode, registry access and available disk space if a container fails. Inspect the migrator and seed logs in Aspire before diagnosing a waiting API. Use a distinct LocalResources__Prefix for a separate dataset. Stop competing development servers on ports 5173 and 5174. Trust the local development certificate if the browser rejects HTTPS. Install Chromium with the Playwright script from the same Release build when PDF rendering fails. Mailpit captures development mail locally.

## Optional live Arabic regression

Use a disposable local PostgreSQL instance with a fresh root tenant, a mail sink and local model services. Start the launcher as described in [the setup guide](START-HERE.en.md). From another Bash shell in the checkout, enter the disposable admin password when prompted.

```bash
(
  read -rs -p 'Test admin password: ' GHAYL_AI_TEST_ADMIN_PASSWORD
  echo
  export GHAYL_AI_TEST_ADMIN_PASSWORD
  GHAYL_AI_TEST_ALLOW_MUTATIONS=1 python3 validation/arabic_answer_check.py
)
```

The test uses only `http://127.0.0.1:5080` and the root tenant. It creates a private synthetic collection, checks a seven-year answer, replaces the document with a three-year rule, checks the old citation is unavailable, verifies the new answer and asks about a missing approver. It requests deletion of the test collection in a final cleanup step. Discard the database after testing. The narrow phrase and citation checks do not estimate general Arabic accuracy.

### اختبار الإجابات العربية محليًا

استخدم قاعدة بيانات مؤقتة منفصلة للتجربة وحساب المسؤول في المؤسسة `root` مع ملتقط بريد محلي. شغّل التطبيق وفق [دليل التشغيل](START-HERE.md)، ثم نفّذ الأوامر أعلاه في نافذة Bash ثانية وأدخل كلمة مرور مسؤول التجربة عند الطلب. يفحص الاختبار تطابق الإجابة والاقتباس عند تغيير مدة الاحتفاظ من سبع سنوات إلى ثلاث، وتعذّر فتح الاقتباس القديم، والامتناع عند غياب اسم صاحب صلاحية الإتلاف. يطلب حذف المجموعة الخاصة بعد الاختبار. تخلّص من قاعدة التجربة بعد الانتهاء. تتعلق النتيجة بهذه الحالات المحددة فقط.
