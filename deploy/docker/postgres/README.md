# PostgreSQL 18.7

Aspire and Compose build the included Dockerfile. Allow access to the upstream registries, Alpine packages and Go modules on the first build. The recipe pins its base images by digest. Validate on Linux amd64 before deployment. A package mirror that no longer serves a pinned version will fail the build. Review and retest any replacement.

For a standalone build from the repository root run `docker build -t ghaylai-postgres:18.7 deploy/docker/postgres`. For integration tests set `GN_TEST_POSTGRES_IMAGE=ghaylai-postgres:18.7` in the test process.

## Existing data

Changing the local resource prefix creates distinct volumes. An empty database after changing the prefix does not indicate that the previous volume was migrated. Record the previous volumes, PostgreSQL version, roles, extensions, encoding and ICU locale. Stop writes and retain a verified backup of every database, role grants and associated object storage. Keep the source intact.

Restore to a separate matching cluster. Never mount an older major version's data directory directly. For the bundled development cluster use UTF8, C locale and the ICU locale en-US-u-ka-shifted. Compare collation versions and rebuild affected indexes if needed. Run DbMigrator list-pending, apply and list-pending again against the isolated target without demo seeding. Verify tenant counts, permissions, attachments and ranked chat matches before switching traffic. Reconcile any new writes before rollback.
