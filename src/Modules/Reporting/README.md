# Report rendering

The API renders PDF on demand in a separate sandboxed Chromium browser for each document. Install the browser on the API machine under the account that runs the application. The browser revision is tied to the Microsoft.Playwright package in Directory.Packages.props. Reinstall the matching browser whenever that version changes.

Build the generated API in Release mode. In its bin/Release/net11.0 directory run:

```powershell
pwsh ./playwright.ps1 install chromium
```

On Linux install OS dependencies while building the image with `pwsh ./playwright.ps1 install-deps chromium`. Make the browser installation accessible to the unprivileged API account with a consistent PLAYWRIGHT_BROWSERS_PATH. For cross-platform publication set `-p:PlaywrightPlatform=all`. The matching Microsoft Playwright .NET Noble image includes the browser, system packages and the pwuser account. Use a non-root account and enable Chromium user namespaces. Docker deployments can apply the supplied chromium-seccomp.json with `--security-opt seccomp=/path/to/chromium-seccomp.json`. This profile comes from the Microsoft Playwright Docker examples ([source](https://github.com/microsoft/playwright/blob/v1.64.1/utils/docker/seccomp_profile.json)). Use container memory and process bounds appropriate to the concurrent render limit.

Options in the API configuration under Reporting include MaxExportRows (2000), MaxPreviewSize (100), MaxScopeMemberships (20000), MaxFileBytes (8388608), TimeoutSeconds (60), MemoryMiB (1152 for the shared browser) and MaxConcurrent (2 per API instance). A dataset over the export limit must be narrowed. No generated documents are stored by the service.

The embedded Tajawal subsets retain their SIL Open Font License in Assets/OFL.txt. HTML print output requires a browser with A4 print CSS and page-margin box support for page numbers. PDF uses the pinned Chromium revision.

Invoices and reports use the same isolated Chromium print engine. Install the pinned browser for the API account on Windows or configure unprivileged user namespaces on Linux. Docker Compose supplies the project seccomp profile. PDF generation on AWS Fargate is currently unsupported. The cloud deployment definitions are retained.

The API starts one sandboxed Chromium process on demand. Each invoice or report gets a new offline browser context, served only an in-memory document with a restrictive content security policy. The context is closed after each render. A disconnected browser is recreated on the next print attempt. The configured browser memory budget is shared across its concurrent contexts.
