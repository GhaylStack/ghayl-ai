# غيل AI · Ghayl AI

**Independent, self-hosted institutional knowledge assistant. Arabic and English.**

Version **1.0.0** · [Download](https://github.com/GhaylStack/ghayl-ai/releases/tag/v1.0.0) · [العربية](README.ar.md) · [Quick start](START-HERE.en.md) · [Libraries and roles](docs/libraries.md) · [Validation](docs/release-scope.md)

Ghayl AI brings private document collections, permission-aware search, grounded answers, summarization and structured extraction into one workspace. Optional local OCR and recording transcription turn images and audio into source documents; saved knowledge workflows and approved local-folder imports use the same permissions. The API, database, UI and language models run under the institution's control. No paid AI API key is required.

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

## First run on Linux x86-64

Start in the extracted source directory. Use .NET SDK 11.0.101, PostgreSQL 18.7, Node.js 24 with npm, Python 3 and a compatible local llama.cpp server. Follow the [setup guide](START-HERE.en.md) to create a separate database, set `DatabaseOptions__ConnectionString` privately and install optional media tools.

```sh
python3 scripts/prepare-local.py --skip-media
python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server
```

Open [Ghayl AI](http://localhost:5174) and sign in to tenant `root` as `admin@root.com`. The first password comes from `DEMO_PASSWORD` in the private file `deploy/local/.env`. Change it at first use. Use `--seed-demo` only with a disposable database. The local launcher uses Development settings and loopback ports. Do not expose it as a production web server.

## Services and support

Model weights are separate downloads. The first command checks the pinned SHA-256 of [Qwen3.5-4B Q4_K_M](https://huggingface.co/unsloth/Qwen3.5-4B-GGUF) and [Qwen3 Embedding 0.6B Q8_0](https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF). The pair uses about 3.38 GB of disk before other dependencies. The measured CUDA profile uses `--chat-gpu-layers 99`, one generation slot and CPU embeddings. CPU-only performance depends on the host. Under **Model & services**, check each service separately. OCR, recording transcription and external connectors have additional prerequisites. Review cited passages before relying on an answer.

See [scope and measured evidence](docs/release-scope.md), [upgrade and restore](START-HERE.en.md#upgrade-and-restore), [limitations](KNOWN-LIMITATIONS.md), [source approval](docs/features/source-approval.md) and [release history](CHANGELOG.md). Keep institutional files, credentials and test reports outside the source archive.

Ghayl AI source uses the [MIT license](LICENSE). Retain [NOTICE](NOTICE) and [third-party notices](THIRD-PARTY-NOTICES.md). Downloaded components carry their own licenses.
