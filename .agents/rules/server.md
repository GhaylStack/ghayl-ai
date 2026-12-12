# Server and data rules

Trace a request from `src/Host/GhaylAI.Api` through the affected module and its tests. Preserve existing contracts or coordinate migration, rollback and client compatibility.

- In `src/Modules/Knowledge`, use KnowledgeAccess with authenticated tenant and actor. Filter authorized current revisions before materializing evidence. Recheck every supplied dependency after generation and on history, source, export and workflow reads, including uncited evidence. Deny stale or unknown grants. Test tenant, role, revision, deletion and concurrent revocation with independent requests and persisted data.
- In `src/Modules/Automation`, keep steps typed and allowlisted. Treat documents, transcripts and model output as data. Never derive authority, a shell command or a network destination from them. Reauthorize writes against the exact approved action. Preserve connector source permissions.
- Bound bytes, decompression, parser work, subprocesses, network destinations, concurrency and time. Propagate cancellation and clean up on failure. Keep remote providers opt-in. Distinguish unavailable, busy, refused and supported answers. Never silently substitute retrieval modes.
- Use synthetic fixtures. Keep credentials, prompts, source text and answers out of general logs, audit previews, entity diffs and captures. Inspect actual HTTP, EF and storage outcomes with harmless markers. Apply retention and erasure to copied content. Report uncertainty privately via [security guidance](../../SECURITY.md).
