# Production deployment checkpoint

This Compose configuration targets an isolated Linux Docker Engine. The API waits for migration and for the database, cache and both model endpoints to be ready. Local verification covers Compose parsing and configuration checks. Complete a clean install, workload acceptance, offline operation and a restore before institutional deployment.

## Prepare the host and artifacts

Use a Linux x86-64 host for the existing llama.cpp image recipe. Obtain the artifacts below from the exact candidate, record their image digests and source revision, and import the verified images into the target engine. The stack uses preloaded images and disables registry pulls.

| Environment value | Existing build definition |
| --- | --- |
| GHAYL_PROD_POSTGRES_IMAGE | deploy/docker/postgres/Dockerfile, PostgreSQL 18.7 |
| GHAYL_PROD_REDIS_IMAGE | deploy/docker/maintenance/Dockerfile, valkey-alpine target |
| GHAYL_PROD_MIGRATOR_IMAGE | src/Host/GhaylAI.DbMigrator/Dockerfile |
| GHAYL_PROD_LLAMA_IMAGE | deploy/local/llama.Dockerfile, llama.cpp b12977 |
| GHAYL_PROD_API_IMAGE | src/Host/GhaylAI.Api/Dockerfile |
| GHAYL_PROD_ADMIN_IMAGE | clients/admin/Dockerfile |
| GHAYL_PROD_DASHBOARD_IMAGE | clients/dashboard/Dockerfile |

Build the web images from the repository root with `docker build -f clients/admin/Dockerfile .`
and `docker build -f clients/dashboard/Dockerfile .`. The build context supplies the
curated license and notice files, which the images store under `/usr/share/doc/ghaylai/`
outside their web roots. Build the API and DbMigrator from the integrated source
revision containing their committed NuGet lockfiles.

Use distinct verified image references for each version. The existing image recipes resolve dependencies while building. Stage images and assets on an authorized preparation host and verify the artifact manifest before transferring or starting services.

Set GHAYL_PROD_ASSETS to an absolute directory with this layout. The runtime flags reuse the local preview profile and still require workload acceptance on the target host.

    models/ghayl.gguf
    models/embedding.gguf
    ocr/tessdata/ara.traineddata
    ocr/tessdata/eng.traineddata
    meetings/ggml-base.bin

Set GHAYL_PROD_FILES to an absolute, dedicated storage directory with existing uploads, public and private child directories. Give the API image's non-root UID the needed read/write access. Keep private files inaccessible to other host users. Source-folder connectors need their own reviewed, read-only mounts and access tests.

## Set operator configuration

Create a mode-0600 environment file outside the checkout. Supply the seven checked image references above, the two absolute directories, and the values below. Use independently generated hexadecimal values for the DB and Redis passwords so the application connection strings can parse them. Use a separate strong signing key and jobs dashboard credentials.

    GHAYL_PROD_DB_PASSWORD
    GHAYL_PROD_REDIS_PASSWORD
    GHAYL_PROD_JWT_KEY
    GHAYL_PROD_JOBS_USER
    GHAYL_PROD_JOBS_PASSWORD
    GHAYL_PROD_API_HOST
    GHAYL_PROD_ADMIN_HOST
    GHAYL_PROD_DASHBOARD_HOST
    GHAYL_PROD_PROXY_IP

The three hostnames contain no scheme, path or port. Configure your TLS proxy to preserve the original Host and replace client-supplied forwarded headers. Set GHAYL_PROD_PROXY_IP to the immediate proxy address observed inside the API container. Confirm the trusted scheme and client address after startup. HTTP binds to host loopback on ports 8080–8082 by default. Set GHAYL_PROD_API_PORT, GHAYL_PROD_ADMIN_PORT and GHAYL_PROD_DASHBOARD_PORT if needed. PostgreSQL, Valkey and both model servers use internal networks.

Build the API image from a revision that includes authenticated file delivery and the local static-file guard. Keep the proxy's deny rule for the normalized `/private` path and its descendants as a second boundary. The browser uses the authenticated Files content route for private bytes. Check same-tenant authorized download and inline preview, cross-tenant denial, denial after access is revoked, and public file continuity before using institutional data. Keep the local API port and Docker control restricted to trusted host users. See [protected file delivery and upgrade checks](../../docs/features/private-file-delivery.md).

This stack uses the application's environment-based configuration. Users who can inspect the Docker daemon can read container settings. Restrict access to the environment file, rendered Compose configuration and diagnostic output. Use config --quiet for syntax validation.

SMTP is optional for the core local path. Supply GHAYL_PROD_SMTP_HOST, GHAYL_PROD_SMTP_PORT, GHAYL_PROD_SMTP_SECURITY, GHAYL_PROD_SMTP_USER, GHAYL_PROD_SMTP_PASSWORD and GHAYL_PROD_MAIL_FROM for an authorized mail service. Verify account confirmation and password reset separately.

## Bootstrap and apply upgrades

Run from an authorized project checkout as an operator. Choose unique project, storage and loopback bindings for a disposable acceptance instance. Set GHAYL_PROD_ENV_FILE to the absolute path of the private configuration file.

    compose() {
      docker compose -f deploy/production/compose.yml \
        --env-file "$GHAYL_PROD_ENV_FILE" -p ghayl-ai-production "$@"
    }
    compose config --quiet
    compose up -d --no-build --wait postgres redis

Bootstrap a new installation once. The migrator's root-only seed reads the password from the invoking process. The subshell limits that variable's lifetime.

    (
      read -r -s -p 'Root bootstrap password: ' Seed__DefaultAdminPassword
      printf '\n'
      test -n "$Seed__DefaultAdminPassword" || exit 1
      export Seed__DefaultAdminPassword
      compose run --rm --no-deps -e Seed__DefaultAdminPassword migrator apply --seed --tenant root
    )

After a successful bootstrap, start the application.

    compose up -d --no-build --wait
    curl -fsS http://127.0.0.1:8080/health/ready

Verify the root operator can sign in and rotate the bootstrap password. Updates use the migrator's apply command without seed. Back up and stop API writers before changing image versions, then run the staged migration and restart only after it succeeds. Never remove existing volumes as part of an upgrade.

## Opt in to versioned Knowledge indexing

The default Compose configuration keeps ordinary Knowledge retrieval. The optional `compose.knowledge-index.yml` overlay configures two pinned Qwen3 embedding profiles for tenant-by-tenant activation. Use matching API and DbMigrator images built from the integrated source containing `20261211090000_VersionedKnowledgeIndex`. Apply the normal upgrade before serving traffic. The migration adds index storage without starting or activating a generation. Existing installations do not need reseeding.

Supply these values in the private environment file. Compare each file's SHA-256 with its approved model receipt before startup. Use absolute file paths and keep the approved files immutable for the activation and rollback window.

| Environment value | Purpose |
| --- | --- |
| `GHAYL_INDEX_PRIMARY_GGUF` | Verified primary Qwen3 GGUF file |
| `GHAYL_INDEX_PRIMARY_SHA256` | Full lowercase SHA-256 of the primary file |
| `GHAYL_INDEX_CANDIDATE_GGUF` | Verified candidate Qwen3 GGUF file |
| `GHAYL_INDEX_CANDIDATE_SHA256` | Full lowercase SHA-256 of the candidate file |

Both processes reuse the prepared llama.cpp image. Each advertises `ghayl-embed-<full SHA-256>` for its own read-only model file. The overlay uses 1024 dimensions, a 2049-token context, and 2048 for the API input limit and llama.cpp batch and microbatch sizes. Confirm that the approved profiles use these settings and that the host can run both instances together. The application checks the advertised alias and response dimensions. The operator verifies the model bytes before launch.

The embedding containers share the API container's network namespace and listen on its loopback ports 8100 and 8101 with no published ports. The embedding processes share the API container's network reachability. The API still waits for the migrator, PostgreSQL, Valkey and Chat. The embedding containers start once the API container exists, so API readiness alone cannot establish that both embedding profiles are ready.

Use a Compose version that supports the `!override` and `!reset` merge tags. Set `GHAYL_PROD_PROJECT` in the invoking shell. Use a unique project, dedicated files and host ports for an isolated pilot. Use the existing project and storage only for an authorized upgrade. After the backup and migration steps above, keep ingress drained while starting and checking the services.

```sh
index_compose() {
  docker compose -f deploy/production/compose.yml \
    -f deploy/production/compose.knowledge-index.yml \
    --env-file "$GHAYL_PROD_ENV_FILE" -p "$GHAYL_PROD_PROJECT" "$@"
}

index_compose config --quiet
index_compose up -d --no-build --wait api embedding embedding-candidate
index_compose ps api embedding embedding-candidate
```

Check API readiness and both embedding services' health before reopening ingress. Verify the primary profile with the authenticated Knowledge status endpoint. Sign in as the tenant administrator and follow the [Knowledge indexing runbook](../../docs/features/knowledge-versioned-index.md) to stage the candidate, build it and switch or roll back. Recreate both embedding containers when replacing the API container and repeat the health checks. Retain matching loopback profiles for active generations and rollback.

## Optional Chromium sandbox profile for PDF reports

Report rendering launches Chromium as the API user with its browser sandbox enabled. Some Docker policies prevent that user from creating the Linux user namespaces Chromium needs. If the target already supports sandboxed rendering, keep the default configuration. If Chromium reports no usable sandbox, review the host policy and this opt-in overlay with the operator.

The overlay replaces the Engine's default seccomp policy **for the entire API container**, including all child processes. It permits namespace operations used by Chromium. Compare the full profile against the target Engine's policy before enabling it. The API keeps its existing non-root user and capabilities. Host restrictions can still prevent launch. Keep sandboxing enabled.

The [profile](playwright-sandbox/seccomp_profile.json) is an unmodified copy from [Microsoft Playwright v1.65.2 at commit be480cb](https://github.com/microsoft/playwright/blob/be480cb5adbb37990e8c7042025ae2dedfdc330a/utils/docker/seccomp_profile.json). Playwright describes its Docker profile in the [browser isolation guidance](https://playwright.dev/docs/docker). Keep the upstream [Apache 2.0 license](playwright-sandbox/LICENSE) and [notice](playwright-sandbox/NOTICE) with the profile. Review the policy and renew the digest and runtime checks when changing Playwright or the Engine.

From the checkout root, verify the local file on the Compose client. Stop on any error. Use the same private environment file and project name as the intended installation.

```sh
export GHAYL_PROD_CHROMIUM_SECCOMP="$PWD/deploy/production/playwright-sandbox/seccomp_profile.json"
printf '%s  %s\n' cc3e61cabda6bbc1e53e54d27ba4d55a9d3be829b6dd1a596f4a7b31b1cc7849 \
  "$GHAYL_PROD_CHROMIUM_SECCOMP" | sha256sum --check || exit 1
docker compose -f deploy/production/compose.yml \
  -f deploy/production/compose.chromium-sandbox.yml \
  --env-file "$GHAYL_PROD_ENV_FILE" -p "${GHAYL_PROD_PROJECT:?Set the installation project name}" config --quiet
```

When using versioned indexing, include its overlay immediately after the base file and supply its model settings. Keep the same file list for subsequent Compose operations. Recreate the API when changing policy and follow the indexing instructions for dependent services. Verify a synthetic report renders as a PDF through the application on the target host. A configuration check alone cannot establish browser compatibility. If the policy is unsuitable, remove the overlay, recreate the affected services and keep PDF rendering out of service until the sandbox works.

## Acceptance and recovery

The named database and key-ring volumes and the three file directories contain persistent state. Valkey's persistent `/data` includes the API Data Protection keys. Keep the JWT signing material and sensitive operator configuration separately escrowed.

1. Record the source revision, image digests and enabled storage provider. Quiesce the API and any external writers before making a coordinated backup. Keep frontends unavailable to users during the maintenance window.
2. Export the application database with `pg_dump --format=custom` from the pinned PostgreSQL image. Retain the roles and permissions needed to restore to an isolated database. Confirm the archive lists its expected schemas with `pg_restore --list`.
3. Keep database writes quiesced while archiving the dedicated file directories. Stop Valkey cleanly before archiving its data volume so the complete persisted key ring is included. Record file counts, archive sizes, SHA-256 digests and the backup timestamp before resuming the original deployment. Restrict archives and configuration escrow to recovery operators.
4. Prepare a distinct Compose project, empty PostgreSQL and Valkey volumes and a separate file mount. Verify the backup hashes. Restore ownership and permissions, restore the database archive with `pg_restore --exit-on-error`, and restore the key-ring archive while its service is stopped. Use the approved escrowed configuration with isolated ports and origins.
5. Start the isolated services, apply the same-revision migrator without seeding, and record readiness and restore time. Test authorized sign-in and document reads, source revisions and revocation, protected file delivery, and an application value protected by the restored key ring. Keep recorded test results with the backup manifest.

Run an isolated fresh install, repeated migration, upgrade and restore. Exercise the bilingual UI, model evaluation, OCR, meetings and workflows on the prepared images. Check resource bounds and confirm the offline core path with host outbound access disabled.
