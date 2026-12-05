# غيل AI · Ghayl AI

**Independent, self-hosted institutional knowledge assistant. Arabic and English.**

Version **0.1.0-preview.1** · [العربية](README.ar.md) · [Quick start](START-HERE.md) · [Libraries and roles](docs/libraries.md) · [Validation](docs/validation.md)

Ghayl AI brings private document collections, permission-aware search, grounded answers, summarization and structured extraction into one workspace. The API, database, UI and language model run under the institution's control. No paid AI API key is required. The source repository is private during this development phase.

This independent application was generated from GhaylStack 1.0.1 at commit `0c3f240225453a945dd9dab3c43df26d3a7fab2f`. Users do not install a second GhaylStack application. Original license and attribution notices are preserved.

## Included

| Service | Behavior |
| --- | --- |
| Knowledge library | Private or tenant-wide collections, explicit member grants and owner-managed changes. |
| Document ingestion | UTF-8 TXT/Markdown, DOCX and text PDFs, with page/section provenance and bounded uploads. |
| Search | Local multilingual semantic or hybrid search, plus an explicit Arabic-normalized lexical mode; only authorized current-version chunks enter retrieval. |
| Ask Ghayl | Local model answers with validated citation identifiers and source previews; explicit refusal when evidence is absent or model output is invalid. |
| Document assistants | Summarize or extract fields from a selected document within the documented context limit. |
| Conversation history | Private to its owner; permissions and versions are rechecked before displaying old answers. |
| Workspace | Arabic/English, RTL, responsive layout, light/dark themes. |
| Institutional foundation | Identity, roles, organizations, auditing, notifications and an API inherited from GhaylStack. |

Private collections do not automatically become readable by unrelated tenant administrators. The server checks collection permissions and tenant boundaries before retrieval, before/after generation, and when opening sources or history. Revoked, deleted or replaced evidence causes historical answers to be redacted.

## Run locally

The container preview targets Linux x86_64. Install Python 3 and a local container engine with Compose, then:

```bash
git clone --branch work/ghayl-ai-preview https://github.com/GhaylStack/ghayl-ai.git
cd ghayl-ai
python3 scripts/prepare-local.py
docker compose --env-file deploy/local/.env -f deploy/local/compose.yml up --build -d
```

Preparation generates local secrets and downloads two pinned, checksum-verified models: Qwen3-4B-Instruct-2507 Q4_K_M for generation (~2.50 GB, GGUF published by Unsloth), and multilingual E5-base Q8_0 for retrieval (~303 MB). Initial dependency/model downloads need internet; document processing, embedding and generation use local services. The supplied configuration selects semantic retrieval by default.

Open **http://localhost:5174**, choose tenant **acme**, and sign in as **admin@acme.com** with `DEMO_PASSWORD` from the locally generated `deploy/local/.env`. The preview seeds synthetic accounts/data. Ports bind to loopback. Keep this environment file private.

For the native .NET/PostgreSQL/llama.cpp route, ports and troubleshooting, see [START-HERE.md](START-HERE.md). The [validation report](docs/validation.md) distinguishes tests executed on the current code from historical receipts and container configuration that has not been executed in this environment.

## Technology

.NET/ASP.NET Core/EF Core 11, PostgreSQL 18.7, React 19.3, TypeScript 6.0, Vite 8.4, Tailwind CSS 4.3, Microsoft.Extensions.AI.Abstractions 11.0.1, PdfPig 0.1.16 and a local llama.cpp endpoint. Exact versions live in the central NuGet manifest and npm lockfile.

“Latest compatible” is deliberate: TypeScript 7 lies outside the current typescript-eslint peer range; Finbuckle 11 needs a coordinated migration of the vendored EF adapter. The tested local runtime is pinned to **llama.cpp b12977**. The pinned binary corresponds to the same source commit as stable v1.1.1; the exact downloaded artifact and hashes are recorded in the dependency audit.

The local retrieval adapter uses 768-dimensional multilingual E5-base embeddings with the model's query/passage prefixes and bounded token windows. It ranks only documents authorized for the current tenant/user and current revision. A bounded process-memory vector cache is used; no pgvector service or persistent vector index is required by this implementation.

Choose `lexical`, `semantic` or `hybrid` explicitly. If the embedding service is unavailable, semantic/hybrid requests fail with a service-unavailable response; the application does not silently substitute a different search mode. The interface exposes a deliberate lexical option and reports the mode actually used.

The current synthetic E5-base comparison found all required evidence within the first five results for **37/40** answerable questions in both semantic and hybrid modes, versus **26/40** for lexical. Semantic remains the supplied default; this tie does not establish general superiority over hybrid. Arabic questions over English-only evidence remain weak: semantic and hybrid passed **1/4** such cases. This retrieval-only run generated no answers. The separate full Qwen 4B attempt failed operationally: **5 API responses returned and 45 request errors across 50 attempted cases**, followed by a live UI failure at model availability. Its root cause has not been established, and these counts are not answer-accuracy percentages. See the [retrieval comparison](validation/retrieval-e5-base-comparison.json), [preserved failed run](validation/generation-runtime-qwen4b-failure.json) and [validation interpretation](docs/validation.md).

See [every central/direct library and its role](docs/libraries.md), [dependency review](docs/dependency-audit.md), and [third-party notices](THIRD-PARTY-NOTICES.md).

## Preview boundaries

Semantic and hybrid retrieval are implemented for a bounded local collection workload; measured retrieval and answer quality are reported separately in [validation](docs/validation.md). OCR, meeting transcription, enterprise connectors and a general agent workflow builder are not implemented. Original uploaded binaries are not retained by Knowledge ingestion; extracted text and provenance are stored in PostgreSQL. Generation uses a strict answer/citation/evidence-status JSON schema, but a valid structure or citation does not prove that every claim is correct. A previous Qwen 1.7B quality baseline was stopped after material errors; changing to Qwen 4B does not itself establish production quality.

Default limits: 8 MiB uploads, 500,000 extracted characters and 100 PDF pages. Full-document summarize/extract accepts up to 24,000 characters. Lexical retrieval is capped at 20,000 authorized current chunks; semantic/hybrid retrieval defaults to 2,000. The vector cache is limited to 32 MiB with 15-minute expiry. E5 queries must fit its configured 512-token input budget; passages use overlapping bounded windows. Requests beyond supported bounds fail explicitly. These are resource limits, not load-test results. See [KNOWN-LIMITATIONS.md](KNOWN-LIMITATIONS.md) and [security review](docs/security-review.md).

## Free operation and ownership

No subscription, premium gate or paid model API is required for the supplied deployment. The institution supplies compute, storage and electricity. Optional inherited cloud adapters are not configured by the local preview. GitHub hosted runners are not enabled automatically.

Application source is MIT licensed. Dependencies retain their own licenses, including Apache-2.0, PostgreSQL, LGPL and the source-available license of a build-time analyzer. Free use does not mean every dependency has the same license. See `LICENSE`, `NOTICE`, `THIRD-PARTY-NOTICES.md` and `licenses/`.
