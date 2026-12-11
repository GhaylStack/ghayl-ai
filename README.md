# غيل AI · Ghayl AI

**Independent, self-hosted institutional knowledge assistant. Arabic and English.**

Version **0.1.0-preview.1** · [العربية](README.ar.md) · [Quick start](START-HERE.md) · [Libraries and roles](docs/libraries.md) · [Validation](docs/validation.md)

Ghayl AI brings private document collections, permission-aware search, grounded answers, summarization and structured extraction into one workspace. Optional local OCR and recording transcription turn images and audio into source documents; saved knowledge workflows and approved local-folder imports use the same permissions. The API, database, UI and language models run under the institution's control. No paid AI API key is required. The source repository is private during this development phase; the product website remains a private, unpublished draft.

This independent application was generated from GhaylStack 1.0.1 at commit `0c3f240225453a945dd9dab3c43df26d3a7fab2f`. Users do not install a second GhaylStack application. Original license and attribution notices are preserved.

## Included

| Service | Behavior |
| --- | --- |
| Knowledge library | Private or tenant-wide collections, explicit member grants and owner-managed changes. |
| Document ingestion | UTF-8 TXT/Markdown, DOCX and text PDFs, with page/section provenance and bounded uploads. |
| Local OCR | Printed Arabic/English text from PNG/JPEG and scanned PDF pages using Tesseract and Poppler, when the tools and selected language files are available; citations retain page numbers and OCR labels. |
| Meeting recordings | Local whisper.cpp transcription of uploaded recordings, with segment timestamps saved as a Knowledge document; requires prepared tools and a multilingual Whisper model. |
| Document revisions | Replace a file or corrected text with an optional `expectedVersion`; a stale version returns 409 before changes, and a successful replacement invalidates old sources and dependent answers. |
| Institutional source review | An owner submits a specific version. A different authorized reader can approve or reject it. The source drawer shows the current version’s status. [Review and retention](docs/features/source-approval.md) |
| Search | Local multilingual semantic or hybrid search, plus an explicit Arabic-normalized lexical mode; only authorized current-version chunks enter retrieval. |
| Ask Ghayl | Local model answers with validated citation identifiers and source previews; explicit refusal when evidence is absent or model output is invalid. |
| Document assistants | Summarize or extract fields from a selected document within the documented context limit. |
| Conversation history | Private to its owner; permissions and versions are rechecked before displaying old answers. |
| Saved workflows | Manually run ordered retrieve/answer/summarize/extract steps with current permissions and revocable result history. |
| Local folder connectors | Manually import or update documents from named, operator-approved folders into an owned collection; sources require an explicit tenant allowlist. |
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

Preparation generates local secrets and downloads the current **measured development candidate**: Qwen3.5-4B Q4_K_M for generation (~2.74 GB, GGUF published by Unsloth), and the official Qwen3-Embedding-0.6B Q8_0 artifact for retrieval (~639 MB). Both are pinned by revision, size and SHA-256 in the [generation metadata](validation/generation-model-metadata.json) and [embedding metadata](validation/embedding-model-metadata.json). Generation uses an 8,192-token context and a 128-token reasoning budget; semantic retrieval remains the supplied mode. **This candidate has not completed integrated acceptance.**

Preparation also stages Arabic/English OCR language data and Whisper assets unless media preparation is explicitly skipped. Initial dependency/model downloads need internet; document processing, embedding, generation and transcription use local services.

OCR requires Tesseract, its selected language files and Poppler for scanned PDFs. Transcription requires whisper.cpp and a local model; FFmpeg is optional for converting additional recording formats. The base options leave OCR and Meetings disabled until a prepared deployment enables them. Connector source folders are empty by default. Installation, actual availability checks and resource limits are documented in [OCR](docs/features/ocr.md), [Meetings](docs/features/meetings.md) and [Automation](docs/features/automation.md).

Open **http://localhost:5174**, choose tenant **acme**, and sign in as **admin@acme.com** with `DEMO_PASSWORD` from the locally generated `deploy/local/.env`. The preview seeds synthetic accounts/data. Ports bind to loopback. Keep this environment file private.

For the native .NET/PostgreSQL/llama.cpp route, ports and troubleshooting, see [START-HERE.md](START-HERE.md). The [validation report](docs/validation.md) distinguishes tests executed on the current code from historical receipts and container configuration that has not been executed in this environment.

## Technology

.NET/ASP.NET Core/EF Core 11, PostgreSQL 18.7, React 19.3, TypeScript 6.0, Vite 8.4, Tailwind CSS 4.3, Microsoft.Extensions.AI.Abstractions 11.0.1, PdfPig 0.1.16 and a local llama.cpp endpoint. Exact versions live in the central NuGet manifest and npm lockfile.

“Latest compatible” is deliberate: TypeScript 7 lies outside the current typescript-eslint peer range; Finbuckle 11 needs a coordinated migration of the vendored EF adapter. The tested local runtime is pinned to **llama.cpp b12977**. The pinned binary corresponds to the same source commit as stable v1.1.1; the exact downloaded artifact and hashes are recorded in the dependency audit.

The configured `Qwen3` retrieval profile uses 1,024-dimensional vectors, LAST pooling, an English retrieval instruction for queries, and document passages without an E5 prefix. Each bounded token window retains the model's terminal EOS token and is normalized before ranking. The 2,048-token input limit includes the query instruction and EOS; the score floor of zero is a ranking setting, not a confidence or answerability threshold. The `E5` profile remains available with its query/passage prefixes and 512-token limit. See the [profile and pinned artifact](validation/embedding-model-metadata.json).

Retrieval ranks only documents authorized for the current tenant/user and current revision. A bounded process-memory vector cache includes the embedding profile and configuration in its identity; the default retrieval path runs without a separate vector database. Tenant administrators can opt into the [durable Knowledge index](docs/features/knowledge-versioned-index.md) for staged reindexing and rollback with pinned local embedding profiles.

Choose `lexical`, `semantic` or `hybrid` explicitly. If the embedding service is unavailable, semantic/hybrid requests fail with a service-unavailable response; the application does not silently substitute a different search mode. The interface exposes a deliberate lexical option and reports the mode actually used.

## Validation checkpoint

The current Qwen3 embedding profile has also passed a **real API retrieval-only run**: **52 functional/access checks**, **40/40** answerable questions with required evidence in the first five semantic and hybrid results, and **4/4** Arabic questions over English evidence. No request, access, citation-integrity or cleanup error was observed. The 50-case run did not invoke answer generation; retrieval success is separate from factual answer accuracy and abstention. See the [integrated retrieval report](validation/retrieval-qwen3-integrated.json).

The independent Qwen3 embedding replay found the required evidence within the first five results for **40/40** answerable questions in both semantic and hybrid modes, including **4/4** Arabic questions over English evidence. It used 19 current documents, 79 chunks and 50 queries; all 129 embedding inputs passed EOS, dimension, token-count and normalization checks. This was an isolated corpus replay, not an API, live-permission, generation or abstention test. Its longest input was 101 tokens, so it does not establish long-window runtime coverage. See the [candidate replay](validation/qwen3-embedding-candidate-replay.json).

The preserved E5-base baseline scored **37/40** for semantic/hybrid and **1/4** across those languages; lexical scored **26/40** in both comparisons. These results describe the synthetic corpus and do not establish general superiority or generated-answer accuracy. E5-base and E5-small remain documented as historical baselines in the [comparison](validation/retrieval-e5-base-comparison.json), [E5-base metadata](validation/embedding-model-e5-base-baseline-metadata.json) and [E5-small metadata](validation/embedding-model-small-baseline-metadata.json).

Qwen3.5 generation was measured in small isolated probes. A 128-token reasoning budget corrected one explicit threshold-comparison error and returned that answer in about 58 seconds on the recorded CPU setup. This single-question result is not a factual-accuracy rate or a full-stack latency guarantee. The arithmetic-helper experiment was not added to the application. The [probe report](validation/qwen35-candidate-probe.json) preserves both successes and rejected outputs; the combined candidate still needs the full API and factual-review gates.

Two later integrated Qwen3.5 attempts also remain below acceptance. The initial feature run timed out during meeting summarization. With a 512-token batch and 64-token microbatch, the meeting and automation APIs passed 13 and 47 checks; the question evaluation then exposed an incorrect threshold comparison in Q001 and a 120-second provider timeout in Q002. The run was stopped while Q003 was in flight; only two question attempts were checkpointed. This incomplete run has no full-set factual score. See the [initial execution](validation/generation-qwen35-initial-feature-execution.json), [preserved question checkpoint](validation/generation-qwen35-batch64-interrupted-progress.json), [request/context audit](validation/model-context-qwen35-batch64-interrupted-audit.json) and [meeting citation review](validation/meeting-assistant-content-review.json).

The historical Qwen3-4B-Instruct-2507 baseline, `20261205T084548-72047c`, returned **21 API responses and 29 request errors across 50 attempted cases**. The model exited with SIGKILL; the sender and exact cause are unconfirmed. The live UI check also failed at model availability. Agent-assisted review of the first 40 answerable cases found **16/40 strict passes**, requiring all material answer-key facts and actual citation support; runtime failures remain failures in that denominator. This review is not human or external certification and does not score the current Qwen3.5 candidate. See the [historical model metadata](validation/generation-model-qwen3-4b-baseline-metadata.json), [preserved run](validation/generation-runtime-qwen4b-q8-failure.json), [first 20 reviews](validation/content-review-qwen4b-first20.json), [next 20 reviews](validation/content-review-qwen4b-last20.json) and [resource diagnosis](validation/model-resource-review-qwen4b-q8.json).

The merged backend passed **211/211 Knowledge and 18/18 Automation tests**, with no failures or skips. This includes three actual OCR fixtures, two meeting-runtime checks and eleven OCR configuration-binding regressions. API and DbMigrator builds passed with zero warnings/errors; a fresh PostgreSQL database passed migration, demo seeding and repeated migration. See the [merged backend report](validation/merged-backend-validation.json).

Actual feature HTTP checks passed **21 OCR, 10 recording and 40 automation checks** with generation deliberately offline. A separate real browser run passed **3/3 journeys** against the live API/database/tools: workflow history and revoked sources, approved connector configuration, and Arabic OCR correction plus an English recording transcript retained while changing language/theme/mobile viewport. See [feature API receipts](validation/ocr-api-nongeneration-acceptance.json), [recording receipt](validation/meeting-api-nongeneration-acceptance.json), [automation receipt](validation/automation-api-nongeneration-acceptance.json) and the [live browser report](validation/feature-live-browser-validation.json). These results do not grade generated answers.

The dashboard also has a **single complete 21/21 passing mocked-API contract run**, with zero failures/skips; TypeScript/Vite and ESLint passed, with 12 pre-existing lint warnings. See the [frontend report](validation/frontend-combined-validation.json). **Full generated-answer acceptance, the generative browser journey and publication gates remain pending.** Follow [validation](docs/validation.md) for the distinct scopes and preserved failures.

See [every central/direct library and its role](docs/libraries.md), [dependency review](docs/dependency-audit.md), and [third-party notices](THIRD-PARTY-NOTICES.md).

## Preview boundaries

Administrators can enable local Arabic-to-English translation for uploaded recordings. Collection managers select it per recording. The timestamped English document inherits the collection’s permissions. Review its wording against the audio. [Meeting configuration](docs/features/meetings.md)

OCR, uploaded-recording transcription and bounded manual knowledge workflows are implemented in source and integrated for validation. OCR can misread printed characters and does not preserve all table/form geometry. Transcription has no live recording, meeting-platform joining or speaker identification. Whisper base produced **42.03% normalized word error rate** on three fixed Arabic FLEURS read-speech clips, covering only 69 reference words; this is a limited measured error rate, not a certification of Arabic meeting accuracy. The [Arabic measurement](validation/meeting-arabic-runtime-validation.json) states its normalization and CLI-only scope. Whisper base remains configured at this checkpoint; the [three-model comparison](validation/meeting-arabic-model-comparison.json) measured small and turbo Q5 at 28.99% and 13.04% normalized word error on the same tiny sample, with longer recorded runtimes. Those measurements do not change the default or certify general meeting accuracy. The application retains extracted text and timestamps, not the original uploaded document or audio binary.

Automation runs one to eight configured steps as a sequence or a dependency graph. Graph branches can require a predecessor to complete or refuse. The runner supports manual execution and records interrupted runs. Local-folder connectors support TXT/MD/PDF/DOCX, preserve imported documents when source files disappear, and treat the folder as authoritative for later syncs. To retain a correction to a source-managed document, edit the source file. See [workflow behavior and limits](docs/features/automation.md) and [protected file delivery](docs/features/private-file-delivery.md). Generation uses a strict answer, citation and evidence-status JSON schema. The full factual evaluation remains a release gate.

Default document limits: 8 MiB uploads, 500,000 extracted characters and 100 PDF pages, of which at most 20 require OCR. Audio has its own 64 MiB and 30-minute limits; a long saved transcript can exceed the **24,000-character** full-document summarize/extract limit. Lexical retrieval is capped at 20,000 authorized current chunks; semantic/hybrid retrieval defaults to 2,000. The vector cache is limited to 32 MiB with 15-minute expiry. Qwen3 queries must fit the configured 2,048-token budget, including instruction and EOS; the retained E5 profile supports up to 512 tokens. Longer passages use bounded overlapping windows. Requests beyond supported bounds fail explicitly. These are resource limits, not load-test results. See [KNOWN-LIMITATIONS.md](KNOWN-LIMITATIONS.md) and [security review](docs/security-review.md).

## Free operation and ownership

No subscription, premium gate or paid model API is required for the supplied deployment. The institution supplies compute, storage and electricity. Optional inherited cloud adapters are not configured by the local preview. GitHub hosted runners are not enabled automatically.

Application source is MIT licensed. Dependencies retain their own licenses, including Apache-2.0, PostgreSQL, native GPL/LGPL components and the source-available license of a build-time analyzer. FFmpeg's terms depend on the installed build. Free use does not mean every dependency has the same license. See `LICENSE`, `NOTICE`, `THIRD-PARTY-NOTICES.md` and `licenses/`.
