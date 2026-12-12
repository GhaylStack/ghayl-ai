# Continuous integration

The three README badges track GitHub Actions on `main`. The workflows run on pushes and pull requests to `main` and support manual runs. Each uses a GitHub-hosted Ubuntu runner with read-only repository access.

| Workflow | Coverage |
| --- | --- |
| [Backend CI](../.github/workflows/backend.yml) | Locked restore, Release API build and Knowledge and Automation tests with the pinned .NET SDK. |
| [Frontend CI](../.github/workflows/frontend.yml) | Dashboard build, lint and Chromium journeys for Knowledge and Automation with simulated API responses. |
| [Website CI](../.github/workflows/website.yml) | Regeneration, release and link validation, script checks, search and motion tests, and comparison with the committed website. |

These checks do not run a live model, verify native OCR or transcription, deploy the website or publish a release.

## Manual private preview

The workflow in [`.github/workflows/preview-ci.yml`](../.github/workflows/preview-ci.yml) is **prepared, not executed**. Its first successful run must be recorded before it is presented as CI evidence. Application acceptance continues to use the separate, recorded local and native validation results.

### Activation and runner requirements

The workflow accepts **manual `workflow_dispatch` only**. Pushes, pull requests, schedules, and changes to this file do not start jobs. The first job additionally requires the private repository `GhaylStack/ghayl-ai` and either `work/r3-dec11-integrated` or `main`; the following jobs depend on it. A run for another repository or ref is skipped, which does not count as validation.

No runner is provisioned or registered by this change. Before a future manual run, an operator needs a dedicated self-hosted Linux x64 runner with all four labels `self-hosted`, `linux`, `x64`, and `ghayl-ai-ci`. Use a clean, disposable runner reserved for this private project, without application credentials, production data, or access to other services. It executes checked-out project code and has Docker daemon access. Review the selected commit before dispatching it; do not expose this runner to fork pull requests.

Required runner software and capacity:

- A maintained GitHub Actions runner at version **2.327.1 or later**, compatible with the pinned Actions' Node.js 24 runtime.
- Git, Bash, Python 3.11 or later, Node.js 24, and Docker Engine with BuildKit support. The setup Actions install/use the .NET SDK from `global.json` and Node.js 24; Python, Docker, and the browser's Linux shared-library dependencies are operator prerequisites.
- Outbound access to the public dependency sources required by the checked-in .NET, npm, Playwright, and Docker configuration. The workflow does not configure private package credentials.
- Enough local memory and disk for one .NET or dashboard build at a time and the API Docker build. The jobs are deliberately chained; the .NET compiler and tests use two logical processors and one MSBuild worker, and dashboard Node processes use a 768 MiB old-space limit. No capacity minimum is claimed to have been measured for this CI runner.

GitHub requires the manual workflow definition to be present on the repository's default branch before `workflow_dispatch` is available. If the preview branch is not the default, the definition must also be made available there through the project's normal review process; then select `work/r3-dec11-integrated` when dispatching. This change does not modify the default branch or repository settings. See [GitHub's manual workflow guidance](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow).

There are no hosted-runner jobs, repository secrets, external paid services, GitHub cache uploads, or artifact uploads configured here. The checkout Action uses GitHub's short-lived, read-only built-in token and does not persist its credentials. Self-hosted infrastructure still has its own operating costs; this configuration makes no claim about an account's billing plan. See [GitHub Actions billing](https://docs.github.com/en/billing/concepts/product-billing/github-actions).

### Checks and their limits

| Job | Checks | Deliberate boundary |
| --- | --- | --- |
| Backend | Restore and Release build of the API, DbMigrator, and PDF worker; Knowledge and Automation tests; EF model-snapshot drift checks for both contexts | Does not start the API, apply migrations to PostgreSQL, or run a language model. Native OCR and Whisper acceptance remain opt-in local gates and are disabled here. |
| Dashboard | `npm ci`, TypeScript/Vite build, ESLint, locked Playwright Chromium, mocked Knowledge/Meetings/Automation journeys | Route-mocked tests establish UI behavior against their fixtures; they are not live API/model evidence. `tests/live` is excluded. |
| Website | Regenerate pages, validate local links/source references/search/release metadata, verify committed output, JavaScript syntax | Does not run `--require-release`, publish Pages, or change the website's publication gate. A valid draft website does not make the application release ready. |
| API image | Build `src/Host/GhaylAI.Api/Dockerfile`, then remove only this run's uniquely tagged image | Compiles bundled native runtime tools where the Dockerfile requires them. Does not download an answer-model artifact, run the image, log into a registry, or push an image. |

The test logs and any local TRX/Playwright output remain on the disposable runner. No workflow step uploads screenshots, traces, test reports, caches, or container layers to GitHub storage. The runner's disposal policy is responsible for its workspace and build-cache cleanup; the workflow never runs a global Docker prune.

The website validation step requires the committed `website/scripts/validate.py` and generated public pages. Integrate the website validation commit with this workflow before enabling it. Keep publication checks separate: a future release must run `python3 website/scripts/validate.py --source-root . --require-release` only after the application's actual acceptance gates pass.

### Pinned official Actions

Pins were checked against the official `actions` repositories' release-to-commit links on **2026-12-05**. Updating an Action means reviewing its official release and replacing the full SHA; the human-readable version comment is not the executable pin.

| Action | Verified release | Executed commit |
| --- | --- | --- |
| `actions/checkout` | [v7.0.1](https://github.com/actions/checkout/releases/tag/v7.0.1) | [`3d3c42e5aac5ba805825da76410c181273ba90b1`](https://github.com/actions/checkout/commit/3d3c42e5aac5ba805825da76410c181273ba90b1) |
| `actions/setup-dotnet` | [v6.1.0](https://github.com/actions/setup-dotnet/releases/tag/v6.1.0) | [`0f4a354dd5547a28c70b7853dbd95d5b67886e73`](https://github.com/actions/setup-dotnet/commit/0f4a354dd5547a28c70b7853dbd95d5b67886e73) |
| `actions/setup-node` | [v7.2.0](https://github.com/actions/setup-node/releases/tag/v7.2.0) | [`8fccf151e3ba8038c300f83b40c8fd1e94f9c5ce`](https://github.com/actions/setup-node/commit/8fccf151e3ba8038c300f83b40c8fd1e94f9c5ce) |

Compatibility and cache inputs are documented by the official [checkout](https://github.com/actions/checkout), [setup-dotnet](https://github.com/actions/setup-dotnet), and [setup-node](https://github.com/actions/setup-node) projects. Both setup Actions have remote dependency caching disabled. The Node.js version is the supported major 24; its installed patch is resolved by the official setup Action, while JavaScript dependencies and Playwright's browser revision follow `package-lock.json`.

### Recording a future run

Record the workflow URL, exact application commit, installed SDK/Node versions, job conclusions, test totals including skips, and any runner-specific prerequisites. A skipped job, a prepared workflow, or a generated report file is not a passing check. Retain the separate native API/PostgreSQL/OCR/meeting/model evidence for the release decision; do not replace those gates with this workflow's unit and mocked tests.
