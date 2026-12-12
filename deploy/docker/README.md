# Deploy ghaylai with Docker Compose

Compose builds PostgreSQL from the [included recipe](postgres/README.md). Review migration guidance before changing volumes.


This brings up the full stack on a single host:

| Service | Image | Host port | What it is |
|---|---|---|---|
| `api` | `ghaylai-local/api:local` (built locally) | `GHAYL_API_PORT` (default 8080) | ASP.NET Core API |
| `admin` | `ghaylai-local/admin:local` | `GHAYL_ADMIN_PORT` (default 8081) | Operator console (nginx + React) |
| `dashboard` | `ghaylai-local/dashboard:local` | `GHAYL_DASHBOARD_PORT` (default 8082) | Tenant dashboard (nginx + React) |
| `migrator` | `ghaylai-local/dbmigrator:local` | — | One-shot: applies EF migrations + seeds the root tenant + creates the default admin user |
| `postgres` | `${COMPOSE_PROJECT_NAME}-postgres:18.7-local` | (internal) | Identity, tenant catalog, module schemas |
| `redis` | `${COMPOSE_PROJECT_NAME}-valkey-alpine:9.2.1-local` | (internal) | HybridCache L2, Data Protection keys, idempotency store |
| `rustfs` | `${COMPOSE_PROJECT_NAME}-rustfs:1.0.7-local` | `GHAYL_S3_PORT` (default 9000), S3 API only | S3-compatible blob store for the Files module ([RustFS](https://rustfs.com)); published because browsers upload to it through presigned URLs |
| `mailpit` | `${COMPOSE_PROJECT_NAME}-mailpit:v1.34.1-local` | `127.0.0.1:GHAYL_MAILPIT_PORT` (default 8025), SMTP 1025 internal | Local mail catcher ([Mailpit](https://mailpit.axllent.org)), only with the `mail-catcher` profile, which `.env.example` enables |

The compose file does **not** include a reverse proxy or TLS terminator. You bring your own edge — Cloudflare Tunnel, AWS ALB, Tailscale Funnel, your existing nginx, anything that can route a TLS subdomain to a host:port on this machine.

## Prerequisites

- Docker Engine 24+ with the Compose plugin (`docker compose version` should print v2.x).
- 2 GB free RAM, 5 GB disk for first-run images + builds.
- Ports 8080–8082, 8025 and 9000 free on the host (or set custom ports in `.env`).

## Five-minute deploy

```bash
cp .env.example .env
$EDITOR .env             # fill JWT_SIGNING_KEY, SEED_ADMIN_PASSWORD, the data-plane passwords, and your four URLs

docker compose up -d --build
```

First run downloads bases + builds four images (~5 min). Subsequent runs are cached.

> **E-mail is not delivered by default.** With `.env.example` as shipped, every e-mail (confirmation, password reset) goes to the bundled Mailpit catcher on the host, not to the recipient. Before real users sign up, switch to your provider as described in [Reading e-mail](#reading-e-mail).

```bash
docker compose logs -f migrator
```

Wait until you see something like `[migrator] DbMigrator completed` and the `migrator` container exits 0. `api`, `admin`, `dashboard` start automatically after.

## Verify it's healthy

```bash
curl -fsS http://localhost:8080/health/live   # API liveness
curl -fsSI http://localhost:8081/ | head -1   # admin SPA — HTTP/1.1 200 OK
curl -fsS  http://localhost:8081/config.json  # admin runtime config — shows GHAYL_API_URL
curl -fsSI http://localhost:8082/ | head -1   # dashboard SPA
curl -fsS  http://localhost:9000/health       # RustFS S3 API
```

## Reading e-mail

By default (`COMPOSE_PROFILES=mail-catcher` and `GHAYL_SMTP_HOST=mailpit` in `.env`) the API sends every e-mail (confirmation, password reset, welcome) to the bundled `mailpit` service, so nothing leaves the host and no SMTP account is needed. Open **http://localhost:8025** on the Docker host to read them and follow the links. A user an operator registers must confirm the e-mail before signing in, and the confirmation link is in that inbox.

The inbox UI is published on the host loopback only, because it holds live password-reset and confirmation links. From another machine, use an SSH tunnel (`ssh -L 8025:127.0.0.1:8025 <host>`).

To deliver real mail, edit `.env` only: set `GHAYL_SMTP_HOST`, `GHAYL_SMTP_PORT`, `GHAYL_SMTP_USERNAME`, `GHAYL_SMTP_PASSWORD` and `GHAYL_SMTP_SECURITY` to your provider's values (`StartTls` for port 587, `SslOnConnect` for 465), set `GHAYL_MAIL_FROM` to a sender your provider accepts, delete the `COMPOSE_PROFILES=mail-catcher` line, then `docker compose up -d` and `docker compose rm -sf mailpit` to drop the running catcher.

## Tune the inactivity timeout

Both frontends sign an idle session out: the admin after 10 minutes and the dashboard after 20, each preceded by a 60-second warning countdown. Set `GHAYL_ADMIN_INACTIVITY_IDLE_MS`, `GHAYL_DASHBOARD_INACTIVITY_IDLE_MS` and `GHAYL_INACTIVITY_WARNING_MS` (positive integers, milliseconds) in `.env` to change them. Unset or empty keeps the default; anything else that is not a positive integer stops the container at start with an error. The frontend containers read them as `GHAYL_INACTIVITY_IDLE_MS` and `GHAYL_INACTIVITY_WARNING_MS`.

## Wire up your external proxy

Point four TLS subdomains at the published ports:

| Public URL (your domain) | Host port |
|---|---|
| `api.example.com` | `8080` |
| `admin.example.com` | `8081` |
| `app.example.com` | `8082` |
| `s3.example.com` | `9000` |

Make sure the URLs you serve match the `GHAYL_API_URL` / `GHAYL_ADMIN_URL` / `GHAYL_DASHBOARD_URL` you set in `.env` — those values are baked into the frontends' runtime `/config.json` (CORS will fail loudly otherwise). They also drive the origins the API is allowed to put inside password-reset and e-mail-confirmation links, with `GHAYL_DASHBOARD_URL` as the default target for links the API sends on an operator's behalf.

Presigned uploads and downloads skip the API: the browser talks to RustFS through presigned URLs, which the API signs for `GHAYL_S3_PUBLIC_URL` (it reaches RustFS itself on the internal `http://rustfs:9000`). Set `GHAYL_S3_PUBLIC_URL` to the URL your proxy serves the S3 port on, and make the proxy forward the original `Host` header: the signature covers it, so a rewritten host fails with `SignatureDoesNotMatch`. RustFS only grants CORS to `GHAYL_ADMIN_URL` and `GHAYL_DASHBOARD_URL`, so a browser on any other origin blocks the PUT.

Public files (avatars, product images) are served without a signature: the API keeps them under the `public/` prefix, hands out `GHAYL_S3_PUBLIC_URL/ghaylai-uploads/public/...` URLs, and `rustfs-init` grants anonymous read on `public/*` of the `fsh` bucket only. Private files live under `private/` and are only reachable through presigned URLs.

**Lock down the S3 port.** Compose publishes `GHAYL_S3_PORT` on all interfaces. Firewall it so only your proxy can reach it, or, when the proxy runs on the same host, bind it to loopback by changing the `rustfs` port mapping to `"127.0.0.1:${GHAYL_S3_PORT:-9000}:9000"`.

## Sign in for the first time

Open `https://admin.example.com`, sign in as:

- **email:** `admin@root.com`
- **tenant:** `root`
- **password:** whatever you set as `SEED_ADMIN_PASSWORD`

Rotate the password from **Settings → Security** immediately.

## Updating

```bash
git pull
docker compose up -d --build
```

The `migrator` re-runs and applies any new migrations idempotently before `api` restarts.

Upgrading from a release where public files had no `public/` prefix: `rustfs-init` re-applies the bucket policy on every `up`, and on start the API moves those files under `public/` (and rewrites the avatar and product-image URLs that point at them) in a background job. Watch `docker compose logs api` for `[Files] moved … legacy public file(s)`; failures are logged, retried by the job scheduler with backoff, and retried again on every API start. Uploads that were presigned before the upgrade are moved when they finalize.

## Backing up

The three named volumes hold all state:

```bash
docker run --rm \
  -v ghaylai_pg_data:/source:ro \
  -v "$PWD":/backup \
  alpine \
  tar czf /backup/pg_data-$(date +%Y%m%d).tar.gz -C /source .
# Repeat for ghaylai_redis_data and ghaylai_rustfs_data.
```

## Swapping in managed services

Single-host compose is the default story; production deployments often point at managed Postgres / Redis / S3. To do that:

1. Comment out the `postgres` / `redis` / `rustfs` service blocks (and `rustfs-init`) AND remove them from the `depends_on:` of `api` and `migrator`.
2. Swap the matching env vars on `api` and `migrator`:
   - `DatabaseOptions__ConnectionString` → your managed Postgres connection string (keep `GSS Encryption Mode=Disable` unless your server uses Kerberos: the chiseled images have no `libgssapi_krb5`)
   - `CachingOptions__Redis` → your managed Redis connection string (`host:port,password=...,ssl=True` etc.). If that Redis is shared with another app or environment, also set `GHAYL_REDIS_KEY_PREFIX` (see [Sharing a Redis server](#sharing-a-redis-server)).
   - `Storage__Provider`, `Storage__S3__*` → your S3-compatible store (drop `Storage__S3__PresignServiceUrl` when the store's own endpoint is reachable from browsers, as with AWS S3)
3. `docker compose up -d`.

The data-plane volumes (`pg_data`, `redis_data`, `rustfs_data`) can be deleted once you've migrated.

## Sharing a Redis server

Every key the API writes to Redis (cache entries, the Data Protection key ring, idempotency locks, quota counters) is unprefixed by default, and the SignalR backplane uses the `fsh-signalr` channel. When two applications, or the QA and production deployments of one, point at the same Redis server, set `GHAYL_REDIS_KEY_PREFIX` (→ `CachingOptions__KeyPrefix` on `api` **and** `migrator`) to a distinct value per app and environment, e.g. `MyApp:prod`. A `defaultDatabase=N` index is not enough: Redis pub/sub ignores the database, so the SignalR backplanes would still cross.

Turning the prefix on for a deployment that already has data:

1. **Copy the Data Protection key ring first.** It moves from `DataProtection-Keys` to `<prefix>:DataProtection-Keys`, and an empty ring cannot unprotect anything protected with the old one: sign-in cookies, reset and confirmation links, and **the webhook signing secrets stored in the database**. Before restarting:
   ```bash
   docker compose exec redis sh -c 'valkey-cli -a "$REDIS_PASSWORD" COPY DataProtection-Keys MyApp:prod:DataProtection-Keys'
   ```
2. Expect a cold cache: cached entries are rebuilt under the new prefix on first use.
3. On a multi-replica (rolling) deploy, old and new pods sit on different SignalR channels until the rollout finishes, so realtime broadcasts between them are lost for that window.

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| `xxx_PASSWORD is required` at `docker compose up` | A required env var is empty in `.env`. The error names the var. |
| Migrator exits non-zero with `Failed to fetch dynamically imported module` | A frontend bundle baked the wrong API URL. Check `GHAYL_API_URL` in `.env` and re-run with `--build`. |
| `OptionsValidationException: SigningKey looks like a sample placeholder` | `JWT_SIGNING_KEY` contains `replace-with` (the framework's placeholder detector). Generate a real key: `openssl rand -base64 48`. |
| API up but admin shows a CORS error | `GHAYL_ADMIN_URL` / `GHAYL_DASHBOARD_URL` in `.env` doesn't match what your external proxy serves. Both go on the CORS allow-list. |
| A reset or confirmation e-mail links to the API instead of the app | Same cause: `GHAYL_ADMIN_URL` / `GHAYL_DASHBOARD_URL` don't match the origins the browser actually uses. Both also feed `FrontendOptions__AllowedOrigins`, and `GHAYL_DASHBOARD_URL` feeds `FrontendOptions__DefaultOrigin`. |
| An avatar or product image doesn't render (`403 AccessDenied` on the image URL) | The URL's key doesn't start with `public/`, or the bucket policy is missing. Check `docker compose logs rustfs-init` (it must exit 0) and the API log for the legacy-file migration. |
| File upload fails in the browser (network error, CORS error, or `403 SignatureDoesNotMatch`) | `GHAYL_S3_PUBLIC_URL` doesn't match what your proxy serves on the S3 port, the proxy rewrites the `Host` header, or the page's origin isn't `GHAYL_ADMIN_URL` / `GHAYL_DASHBOARD_URL` (the RustFS CORS allow-list). |
| No e-mail arrives, or the API logs `The SMTP server does not support the STARTTLS extension` | `GHAYL_SMTP_SECURITY` does not match the server. The bundled Mailpit needs `None`; a provider on port 587 needs `StartTls`, on 465 `SslOnConnect`. |
| `Cannot load library libgssapi_krb5.so.2` in the API or migrator log | A connection string without `GSS Encryption Mode=Disable`. Npgsql tries GSS encryption by default and the chiseled images do not ship the Kerberos library. Harmless, but append the setting to silence it. |
| `migrator` retries Postgres for 2 minutes then fails | Postgres didn't come up — check `docker compose logs postgres`. Most often a `POSTGRES_PASSWORD` change against an existing `pg_data` volume; delete the volume with `docker compose down -v` (destructive) and start over. |

The maintenance Dockerfile keeps the pinned cache, object storage, database administration, mail and bootstrap tools on their upstream images. Each named build stage applies targeted updates from that image’s OS repositories and preserves its original service user. The web builds also apply the audited Alpine fixes.

The default Compose project is ghaylai-local. Docker scopes the writable volumes, local build tags and container names to that project. To run another stack at the same time, select distinct published host ports in .env.

## Updating an existing installation

Use the GHAYL_ names in the new example. Compose accepts earlier environment names as fallbacks. Keep a single definition for each value. Preserve the existing project name, database, storage bucket, key ring, queue names and tenant settings. Update all API instances before deploying the new web clients. Sign in again after the upgrade. The portal uses product-specific browser keys and does not copy credentials from other applications. Keep existing Terraform backend and resource names when upgrading infrastructure. Inspect the plan before applying changes.

## تحديث تثبيت قائم

استخدم أسماء GHAYL_ الموجودة في ملف المثال، واحتفظ بتعريف واحد فقط لكل قيمة. يقبل Compose الأسماء السابقة عند غياب الأسماء الجديدة. حافظ على اسم المشروع وقاعدة البيانات ومخزن الملفات ومفاتيح الحماية وأسماء الطوابير وإعدادات المؤسسات. حدّث جميع الخوادم قبل الواجهات، ثم سجّل الدخول مجددًا. لا تنقل الواجهة بيانات دخول محفوظة باسم تطبيق آخر. حافظ على أسماء موارد Terraform ومخزن الحالة وراجع الخطة قبل التطبيق.
