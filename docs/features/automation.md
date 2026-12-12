# Knowledge workflows and local document connectors

This feature adds the `Automation` module and the dashboard page `/knowledge/automation`. It is separate from the existing institutional approval workflows under `/workflows`.

**Validation checkpoint:** all 18 unit/SQLite integration tests pass and the API host builds with zero warnings and errors. The generated PostgreSQL migration is committed, compiles, and matches the EF model. The four mocked dashboard scenarios also passed in the combined integration checkout. Applying the migration to PostgreSQL and running the real API acceptance scenario remain separate gates; this checkpoint is not a deployable completion claim.

## Saved knowledge workflows

A workflow belongs to its creator in one tenant. It contains one to eight explicitly configured steps, arranged in a sequence or a dependency graph:

| Step | Input | Result |
| --- | --- | --- |
| `retrieve` | Saved query, collection, optional lexical/semantic/hybrid override | Up to five currently authorized source excerpts |
| `answer` | Saved question and collection, optionally a document | Knowledge assistant response and citations |
| `summarize` | Saved instructions and a selected document | Grounded document summary |
| `extract` | Saved field instructions and a selected document | Grounded extraction response |

### Reviewing a saved plan

`GET /api/v1/automation/workflows/{id}/preview` requires the owner, Automation read and execute permissions, current Knowledge access to the collections and explicit documents, and Knowledge ask permission for generation. It creates no run and performs no retrieval or generation. The response gives the workflow ID, revision and validated execution order. Each step retains its zero-based definition ordinal, task settings, collection and document selectors, graph dependencies and condition. Names, prompts, source text, answers and credentials are omitted. A branch may still be skipped. An explicit document version is an observation at preview time. Dynamic sources are resolved during execution.

Pass the returned revision as `expectedRevision` on `POST /api/v1/automation/workflows/{id}/runs`. A changed definition returns HTTP 409 before a run starts. Review the new plan before submitting again. The final revision check follows source validation. Edits after admission cannot replace the selected steps. Existing callers may omit the parameter. Knowledge access is rechecked during execution. The preview grants no write approval, freezes no document contents and provides no automatic retry.

### Execution and history

The builder persists order, names, instructions, collection, document selection, response language and retrieval mode. A step after the first may select the first source document returned by the preceding step. Only that document identifier passes between steps: generated text and source text are never interpreted as new workflow instructions or automatically substituted into later prompts. The selected document is checked against the step's collection before execution.

The dashboard can convert a sequence into a dependency graph while preserving its predecessor relationships. Each graph node has a stable ID and explicit dependencies. The service rejects duplicate IDs, circular dependencies and references to unknown nodes. Independent steps use their definition order as a tie-breaker. A step can require a dependency to complete or to refuse because evidence is unavailable. A source-dependent step uses the first cited document at its recorded revision and checks current access before generation.

Execution is manual and synchronous. In sequences, a refusal stops the remaining steps. In graphs, an explicit refusal branch can run while steps with unmet dependencies are skipped. Cancellation, provider failure or an authorization error stops further execution. There are no arbitrary tools, scripts, outbound messages, web requests, loops, triggers or background schedules. The process permits two simultaneous workflow executions, with a configurable timeout capped at 600 seconds. Each step uses the existing Knowledge services through dependency injection, including their current-document, citation and model safeguards. It does not send a user JWT to a loopback endpoint.

### Requesting cancellation

The run owner can request cancellation through the dashboard run history or `POST /api/v1/automation/runs/{id}/cancel`. The API requires Automation execute permission in the run's tenant. HTTP 202 acknowledges that the cancellation request is recorded. The run shows `cancelling` until the worker settles it.

A committed step checkpoint admits one step. That step may finish and its known result remains in history. After a cancellation request commits, the worker admits no further steps and records the remaining steps as skipped. If an admitted action ends without a known result, the run retains its reconciliation indicator. A worker that stops updating before acknowledging cancellation still appears interrupted after its checkpoint deadline. A cancellation request never restarts the run. Drain older workflow executors before exposing this control during an upgrade so every worker honors the durable transition.

### Permissions and history

`Permissions.Automation.Read`, `.Manage` and `.Execute` are registered as basic permissions. They permit reading, editing and running only the caller's own tenant-scoped workflows. Knowledge collection and operation permissions are checked separately. `Knowledge.Read` is required to use a collection; generated steps also require `Knowledge.Ask`. Automation execute permission and source access are checked again before each step. Long executions clear tracked Knowledge state between operations to avoid reusing an earlier ACL/version snapshot.

Automation run records contain step statuses, conversation/message identifiers and source identifiers, **not copied generated answers or copied source excerpts**. Generated results are read through Knowledge's existing revocable conversation history and remain bound to the original message when the user continues its conversation later. Retrieval results are reconstructed from current authorized document versions and chunk identifiers. If a source changes, disappears or becomes unreadable, the affected result is hidden. The UI also fetches a source again before opening it. Before each Knowledge operation, the run saves the step as running. The outcome replaces that checkpoint on completion. Graph checkpoints retain the node ID and the run retains its original workflow revision. Older checkpoints without node IDs return null. Once the saved timeout plus 30 seconds elapses, a still-running checkpoint appears interrupted. Older runs and runs without a checkpoint use the current configured timeout.

Run summaries and details expose `requiresReconciliation`. An interrupted run needs review. Its unfinished step is flagged, as is a failed or cancelled generation whose Knowledge call may already have saved a conversation. Check the original run revision and Knowledge history before deciding whether to start a new run. The timeout cannot prove a worker has stopped. Reading history never replays a step.

Definitions use an optimistic `revision` token. CRUD and run history persist in the `automation` schema. Deleting a workflow removes its Automation run records; existing Knowledge conversations remain governed by Knowledge permissions and source-history controls.

## Approved local folder connectors

Connectors read document files from operator-configured folders and import them into a collection owned by the caller. They require the non-basic administrative permission `Permissions.Automation.Connectors` plus `Knowledge.Read` and `Knowledge.Manage` for ingestion. Clients select a named `sourceId`; clients cannot submit an absolute path, a relative path or a URL.

Example deployment configuration (replace the example tenant and paths with the actual installation):

```json
{
  "Automation": {
    "AllowedRoots": ["/srv/ghayl-sources"],
    "LocalSources": [
      {
        "Id": "approved-policies",
        "Label": "Approved policy folder",
        "Path": "/srv/ghayl-sources/policies",
        "TenantIds": ["acme"]
      }
    ],
    "MaxFilesPerSync": 100,
    "MaxTotalBytesPerSync": 33554432,
    "MaxDirectoryDepth": 4,
    "MaxWorkflowSteps": 8,
    "ExecutionTimeoutSeconds": 600
  }
}
```

There are no enabled sources by default. A source must have an explicit tenant allowlist and an absolute configured path within an allowed root. The source-list API returns IDs and labels, never host paths. Mount source folders read-only for the API and keep them separate from application configuration, credentials, logs and model files. The local filesystem and source configuration remain under the operator's control; this is not a sandbox for directories concurrently manipulated by an untrusted local process.

### Sync behavior

Manual sync scans a bounded source tree, then processes files in a stable path order. Recognized formats are `.txt`, `.md`, `.pdf` and `.docx`, subject to the existing Knowledge extractor's capabilities. It does not assume that every PDF is extractable or that OCR is available.

The scanner excludes hidden/system files and names associated with application settings and credentials. It rejects symbolic links and reparse points, including in ancestor directories; rejects paths outside the configured root; bounds traversal to 2,000 entries; and rejects duplicate relative paths with case-insensitive comparison. It checks the configured file-count/depth/total-byte limits before writing any documents. Each file is capped at the smaller of Knowledge's upload limit and 8MiB. Total bytes are configurable up to 64MiB and file count up to 100.

The connector stores one mapping per source-relative path with a SHA-256 content hash and imported document identity/version. A change in filename casing uses the same mapping, including when the imported document has to be recreated after deletion. A sync with multiple saved mappings for the same case-insensitive path stops before importing files. An unchanged source does not create another version. A changed source replaces the existing document through Knowledge's versioning and history-purge service. The document update and mapping update share one database transaction, so a retry cannot commit one without the other. A failure stops that sync; prior successfully committed files remain imported and their counts are reported. Source files are never written or deleted.

If a source file disappears, sync reports it as missing and retains its imported document. This protects against accidental data removal when a folder is temporarily incomplete. Removing a connector also retains imported documents. A manually deleted imported document can be re-imported on a later sync. A manually edited document is restored from the connector's source on the next sync, so source-managed documents should be edited in the source folder. Connector name can be edited; source and destination scope are immutable after creation. Duplicate source/destination bindings within a tenant are rejected.

Sync history persists counts for imported, updated, unchanged and missing files, status, time and a bounded error code. For a file-processing failure it also records the source-relative file name so the source administrator can identify it; no absolute host path or file content is copied into the history or audit payloads. Validation responses have Arabic and English catalogs. The process allows one sync at a time; an optimistic connector revision and active-sync record prevent simultaneous syncs of that connector across API instances.

## Institutional connector simulation

SharePoint, Drive, mailbox and ERP contract tests use local fixture responses. Live provider access stays disabled pending approved test resources and scopes. [Simulation and live prerequisites](connector-simulation.md).

## API contracts

All endpoints are authenticated, versioned, tenant-scoped and return `Cache-Control: no-store`.

| Endpoint | Purpose |
| --- | --- |
| `GET /api/v1/automation/workflows` | List owned definitions |
| `POST /api/v1/automation/workflows` | Create a definition |
| `PUT /api/v1/automation/workflows/{id}` | Replace a definition using its revision |
| `DELETE /api/v1/automation/workflows/{id}` | Delete a definition and its Automation runs |
| `POST /api/v1/automation/workflows/{id}/runs` | Execute saved steps |
| `GET /api/v1/automation/workflows/{id}/runs` | List recent run summaries |
| `GET /api/v1/automation/runs/{id}` | Read results after current ACL/version checks |
| `GET /api/v1/automation/sources` | List configured source IDs/labels for this tenant |
| `GET /api/v1/automation/connectors` | List owned connectors |
| `POST /api/v1/automation/connectors` | Bind an approved source to an owned collection |
| `PUT /api/v1/automation/connectors/{id}` | Rename using its revision |
| `DELETE /api/v1/automation/connectors/{id}` | Disconnect without deleting imported documents |
| `POST /api/v1/automation/connectors/{id}/sync` | Run a manual sync |
| `GET /api/v1/automation/connectors/{id}/syncs` | List recent sync records |

## Integration and validation

API and DbMigrator module assembly lists include `AutomationModule`; both hosts and the PostgreSQL migrations project reference `Modules.Automation`. The dedicated design-time EF context factory generated `20261205094415_InitialAutomation`, containing five tables in the `automation` schema with tenant-scoped foreign keys and uniqueness constraints. `has-pending-model-changes` reports no differences. Native application of the migration and the real API journey must still pass before deployment. Run tenant permission seeding/synchronization after adding the module so existing basic roles receive the three workflow permissions; grant `Automation.Connectors` only to designated source administrators. No permission check is bypassed to make a button available.

`src/Tests/Automation.Tests` contains SQLite integration tests for actual ingestion/versioning/mapping persistence and unit/service tests for source bounds, symlinks, tenant/owner isolation, step ordering, refusal, permission rechecks and history redaction. `clients/dashboard/tests/automation/automation.spec.ts` contains mocked UI contract tests for the builder, execution rendering, fresh source viewing, revoked-result hiding, connector payloads/counts and Arabic mobile layout. Mocked UI tests do not establish real model quality or production readiness. Execution of those tests and native migration validation is recorded separately in the project validation report.

### Real API acceptance runner

`validation/automation_api_acceptance.py` reuses the same local-only HTTP client as the Knowledge acceptance runner. Its supervisor must configure a source with ID `acceptance-source`, explicitly bound to the test tenant, and point both that source and `GHAYL_AUTOMATION_TEST_SOURCE_DIRECTORY` at the same dedicated, empty folder. The script refuses an existing nonempty folder or symbolic-link ancestors. It creates a unique synthetic text file, verifies import/unchanged/update/missing behavior, and removes only that file. It leaves the source directory itself to its supervisor.

Use a disposable API/database with `GHAYL_AI_TEST_ALLOW_MUTATIONS=1`, local or disabled mail, and `GHAYL_AI_TEST_ADMIN_PASSWORD` supplied through the environment. Tenant/account overrides follow `knowledge_api_acceptance.py`; defaults are `acme` and `globex`. No password command-line option exists.

```bash
python3 validation/automation_api_acceptance.py --base-url http://127.0.0.1:5080
python3 validation/automation_api_acceptance.py --base-url http://127.0.0.1:5080 --with-generation
```

The default checks lexical retrieval, workflow CRUD/revisions, source replacement, history redaction, basic-user permissions and tenant/owner isolation without requesting generation. The optional flag adds one retrieve→answer workflow against the configured local provider and checks that a later conversation turn cannot replace its original result. The JSON report states whether generation was requested and completed; sourced output is still subject to separate factual review. The runner deletes its own workflows, connector, collection and synthetic user. Knowledge currently has no conversation-delete endpoint: removing the fixture collection purges the generated text and source quotations, while conversation identifiers and synthetic question metadata may remain and are identified in the report.

### Real UI feature acceptance

`clients/dashboard/tests/live/automation.live.spec.ts` is a separate, unmocked Playwright journey. It is enabled only when `GHAYL_AI_E2E_FEATURES=true` and requires the existing `GHAYL_AI_E2E_EMAIL` / `GHAYL_AI_E2E_PASSWORD` environment credentials. It accepts only loopback dashboard/API origins and uses `GHAYL_AI_E2E_TENANT` (default `acme`) against an isolated development database. No model is required: the saved workflow contains one explicit `retrieve` step with `lexical` search.

From `clients/dashboard`, with the API and dashboard already available in the same network context:

```bash
GHAYL_AI_E2E_FEATURES=true npm run test:live -- automation.live.spec.ts --grep feature
```

The workflow test creates a uniquely named private collection and synthetic text through the real API, saves and executes its workflow through the UI, opens the authorized source, reloads persisted run history, checks Arabic mobile presentation, and verifies history redaction after deleting the synthetic source. A second test configures a connector only if the administrative UI and approved `acceptance-source` are available. Otherwise it reports that optional test as skipped. It does not sync the connector, enumerate a source directory, or write source files; real sync is covered by the API acceptance runner above.

The fixture teardown runs in `finally` with its own timeout, even if an assertion fails. It removes only recorded test-created IDs, recovering an interrupted UI save only by its full unique name and expected collection. Cleanup failures fail the test and are attached as sanitized metadata. Tokens remain in memory, tracing/video stay off, and no auth headers or response bodies are written into cleanup diagnostics. Actual screenshots are captured during execution into the live test output directory; adding this harness does not claim that the live journey or screenshots have already passed.
