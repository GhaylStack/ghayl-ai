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

The API's local file adapter stores private files below wwwroot/private and the API serves static files from its web root. The host TLS proxy must reject the normalized /private path and its descendants before forwarding traffic. For nginx, a location matching ^/private(?:/|$) can return 404. Include direct and encoded path requests in the edge tests. Gate institutional data and external exposure on verifying those denials, authenticated download and cross-tenant denials. Keep the local API port and Docker control restricted to trusted host users.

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

## Acceptance and recovery

The named database and key-ring volumes and the three file directories contain persistent state. Valkey's persistent /data includes the API Data Protection keys. Keep the JWT signing material and sensitive operator configuration separately escrowed. Take a consistent PostgreSQL backup and coordinated file and key-ring backups, then restore to a new project and isolated volumes. Verify authorization, source revisions, revocation, key-backed application values and representative files on the restored instance.

Run an isolated fresh install, repeated migration, upgrade and restore. Exercise the bilingual UI, model evaluation, OCR, meetings and workflows on the prepared images. Check resource bounds and confirm the offline core path with host outbound access disabled.
