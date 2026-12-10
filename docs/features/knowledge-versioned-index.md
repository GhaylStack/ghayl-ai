# Versioned Knowledge index operations

Knowledge stores the current extracted chunks in PostgreSQL and ranks only chunks the caller can read. A tenant administrator with `Permissions.Knowledge.ManageIndex` can prepare a durable semantic generation alongside the current one. A generation stores only embedding windows associated with existing chunk IDs. It has no independent source text, grants, or citation authority.

## Configure and verify the profiles

Apply the PostgreSQL migration through the normal application migration process. Before enabling the first generation, check that the repository's Admin permission sync has enrolled the index permission for the tenant. Existing tenant searches continue to work when no generation has been activated.

The primary profile uses `Knowledge:Embedding`. The optional candidate profile uses `Knowledge:IndexCandidateEmbedding` and has its own embedding settings. For each slot supply the loopback model endpoint, model profile, dimensions, input-token limit, query instruction when required, and the lowercase `ModelArtifactSha256`. Start one trusted local embedding process per slot with the operator-verified model and a read-only model file. The process must advertise exactly one alias in `/v1/models`, named `ghayl-embed-` followed by the full SHA-256. Use `sha256sum --check` or the platform equivalent before starting each process. Use the exact backend setting from the approved model receipt. The app checks the pinned alias, embedding settings, and dimensions. The running process and its advertised alias are part of the operator trust boundary.

Durable indexing sends source text to those loopback processes. Configure them to avoid prompt or request-body logging. The existing container-to-container embedding DNS endpoints are unmodified. The durable profiles require loopback on the application host or in its network namespace and reject remote embedding endpoints. An active generation can only use a still-configured matching profile. Retain both local profiles during a transition and rollback window.

## Build and switch

All paths use `/api/v1/knowledge/index` as a prefix and require the current tenant's authenticated administrator. Status returns generation IDs, artifact fingerprints, dimensions, source and progress counts, and the active pointer.

1. Read `GET /`, then create a generation with `POST /generations` and `{"profile":"candidate"}` or `{"profile":"primary"}`. Each tenant can stage one new generation and retain up to three total.
2. Repeatedly call `POST /generations/{id}/advance`. Each call computes at most four chunks and commits only rows still current for that generation. Status shows durable progress across app restarts. A provider failure or timeout leaves incomplete work available to retry. A cancellation or uncertain response can be checked through status.
3. When the staged generation covers the current corpus, call `POST /generations/{id}/activate` with `{"expectedActiveGenerationId":null}` for the first activation, or the last observed active ID. The short database transaction rechecks coverage and the active ID. A source revision racing the build or another active switch can produce a conflict. Check status and repeat the relevant step.
4. Run the pinned retrieval evaluation after switching. For rollback, advance the previous generation if sources changed, then call `POST /generations/{id}/rollback` with the current active ID. The previous profile must still be available and the generation must cover the current corpus. The transaction changes only the tenant's active pointer.
5. Use `DELETE /generations/{id}` to cancel a staged generation or remove a retained inactive one. A generation can be deleted while a batch is preparing, and that batch cannot recreate it. The active generation cannot be removed through this route.

The initial scope is 512 current chunks per tenant and uses the existing application-side bounded ranker. An advance or switch refuses a corpus above that limit. Admin status and operations have API support. The dashboard reindex controls and an automatic worker are future work. This scope has no separate vector store, global activation, or change to the lexical retrieval mode.

When current sources change after activation, semantic retrieval can embed a new authorized passage using only the active generation's exact profile. This read path does not persist the missing vector. Advance the active generation to persist such additions. If a profile is unavailable, semantic/hybrid requests fail explicitly and lexical search remains separately selectable.

Deleting or replacing a source deletes its old chunk records and cascades to stored vectors in every generation. Live ACL changes apply independently of the active generation. Backups containing earlier vectors remain subject to the deployment's existing retention policy. Back up the database before rollout. Application rollback can retain the additive tables. Dropping the migration explicitly drops generated vectors and the active pointer while preserving the source corpus.