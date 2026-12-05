# Development and project generation

Aspire builds PostgreSQL locally. Read the [migration guide](deploy/docker/postgres/README.md) before switching volumes.


Start with the commands in the README. The web and .NET Playwright versions match. Install their shared Chromium build with the README command. The application targets .NET 11, EF Core 11.0.0, Aspire 17.0.0 and Finbuckle 10.2.0. Keep NuGet and npm versions aligned with the project files and the checked-in npm locks. Install the platform's ASP.NET development certificate using `dotnet dev-certs https --trust` where supported. Keep local keys in user secrets or environment variables.

## The g command

Install the .NET 11 SDK, Git, Node.js with npm and Docker. Check for a shell alias named `g` before installing. The CLI does not modify shell profiles.

```sh
dotnet tool install --global GhaylAI.CLI
g doctor
g new MyCompany
```

Use `g new` for interactive choices. A named project uses both React clients and Aspire by default. The optional `--mobile` client is experimental. Use `--skip-install` to defer npm installation and `--git false` to skip repository initialization. Follow the generated README to start the application.

To test local packages, pack both projects into one directory and run `bash src/Tools/CLI/smoke.sh /absolute/path/to/packages`.

## Local CLI

These CLI and packaging commands apply to the starter kit repository. Generated applications omit the CLI and package project. Build the kit source and install the template from your own local package. The CLI accepts an output directory and can add the mobile app. Use a new directory for each run.

```sh
dotnet build src/GhaylAI.slnx -c Release
dotnet pack templates/GhaylAI.NET.StarterKit.csproj -c Release -o ./nupkgs
dotnet new install ./nupkgs/GhaylAI.NET.StarterKit.1.0.1.nupkg
dotnet src/Tools/CLI/bin/Release/net11.0/GhaylAI.CLI.dll new SampleDesk --output ../SampleDesk --mobile --non-interactive --skip-install --git false
```

Omit `--mobile` for the web and backend project. From the output directory use its README with its own solution and AppHost names. Install both web apps with npm ci. Mobile development requires the Expo-compatible Android SDK and emulator or Apple's supported Mac toolchain. See the mobile README.

The CLI portable PDB includes its C# sources, so it can be debugged from a local checkout without a Git remote. The .NET SDK supplies Source Link for supported Git hosts.

## Checks

Run `dotnet test src/GhaylAI.slnx -c Release` with Docker running. Install Chromium for backend print tests as described in the README. In each web app run `npm run build`, `npm run lint`, `npx playwright install chromium` and `npx playwright test`. In the mobile app run `npm ci`, `npm test`, `npm run typecheck` and `npm run lint`.

The API uses independent tenant and permission checks. DbMigrator owns migrations and seeding. Keep module references behind Contracts. Use synthetic data when reproducing issues and check tenant boundaries before submitting a change.

AppHost uses the HTTPS launch profile for both React API proxies. Read the allocated RustFS and Mailpit endpoints in Aspire. To enable pgAdmin on port 5050 for a local Development run, set `DevelopmentTools__PgAdmin=true`. Valkey runs by default. Both administration tools are off by default and excluded in Production and publish mode. To start the optional RedisInsight UI on port 5540, set the AppHost environment variable `DevelopmentTools__RedisInsight=true` after reviewing its terms. If those ports are occupied, map just the host ports in your local AppHost, leaving the resource target ports unchanged.

## Mobile development

Generate with the mobile option to include the Expo app. From clients/mobile run npm ci, set EXPO_PUBLIC_API_URL to the development API origin and run npm start. The included mobile README describes emulator networking, native builds and device prerequisites.

## Testing the delivered database image

Set `GN_TEST_POSTGRES_IMAGE` as described in the database guide to test the local build. The default test image is postgres:18.7-alpine.

For native PDF rendering, install the matching Chromium locally with the Playwright script in the built API output. To isolate the browser, set `PLAYWRIGHT_BROWSERS_PATH` to the same dedicated absolute directory when installing it and when running the API or tests. Use `PLAYWRIGHT_SKIP_BROWSER_GC=1` if your machine also has Playwright browsers for other projects.

## Create an independent application

Run these commands from a clean checkout or extracted source archive. Use an empty output directory. The short name ghayl remains an alias.

```sh
dotnet pack templates/GhaylAI.NET.StarterKit.csproj -o ./nupkgs
dotnet new install ./nupkgs/GhaylAI.NET.StarterKit.1.0.1.nupkg
dotnet new ghaylai -n MyCompany -o ../MyCompany
```

Follow the generated README. Use --mobile true to include Expo or --frontend false --aspire false for a backend-only solution. Review application IDs, signing, contact details and branding before shipping. Retain third-party notices. Maintainers should stage intended source changes, run `python templates/manifest.py` and review the allowlist before packing.

## Troubleshooting

Check Docker Linux mode, registry access and available disk space if a container fails. Inspect the migrator and seed logs in Aspire before diagnosing a waiting API. Use a distinct LocalResources__Prefix for a separate dataset. Stop competing development servers on ports 5173 and 5174. Trust the local development certificate if the browser rejects HTTPS. Install Chromium with the Playwright script from the same Release build when PDF rendering fails. Mailpit captures development mail locally.

## إنشاء مشروع مستقل

نفّذ أوامر الحزمة أعلاه ثم اتبع ملف README في المشروع الناتج. لإضافة الهاتف استخدم الخيار `--mobile true`. عند تعذّر الإقلاع، راجع سجلات الترحيل وتهيئة البيانات في Aspire وتأكد من تشغيل Docker وتوفر منافذ الواجهات. تظهر منافذ التخزين والبريد المحلي في لوحة Aspire. استخدم بادئة مستقلة لكل مجموعة بيانات واحتفظ بنسخة احتياطية قبل النقل.

Publication jobs require explicit repository variables ENABLE_DEV_CONTAINER_PUBLISH or ENABLE_RELEASE_PUBLISH set to true. Leave both unset during validation. Normal build and test jobs remain enabled.
