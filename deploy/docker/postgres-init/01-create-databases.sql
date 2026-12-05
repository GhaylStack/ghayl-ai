-- Postgres init for ghaylai
-- This file runs only on first boot (when the data directory under /var/lib/postgresql is empty).
-- The official entrypoint already selected POSTGRES_DB for this script.

CREATE EXTENSION IF NOT EXISTS pgcrypto;
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- pg_trgm is used by the full-text search GIN indexes (chat search).
CREATE EXTENSION IF NOT EXISTS pg_trgm;
