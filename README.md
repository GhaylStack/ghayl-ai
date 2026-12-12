<p align="center">
  <a href="https://ghaylstack.github.io/ghayl-ai/en/"><img src="branding/showcase/cover.svg" width="100%" alt="Ghayl AI — Ask your documents. Check the source."></a>
</p>

<p align="center"><strong>Ask your documents a question in Arabic or English.</strong><br>
Ghayl AI is a free, open-source workspace for searching documents and transcribing recordings on your own servers. Open a citation to check the exact passage and version behind an answer. No paid AI key is required.</p>

<p align="center">
  <a href="https://ghaylstack.github.io/ghayl-ai/en/#tour"><strong>Take the interactive tour</strong></a> ·
  <a href="https://ghaylstack.github.io/ghayl-ai/docs/en/quickstart/"><strong>Quick start</strong></a> ·
  <a href="https://ghaylstack.github.io/ghayl-ai/docs/en/"><strong>Developer handbook</strong></a>
</p>

<p align="center">
  <a href="https://github.com/GhaylStack/ghayl-ai/actions/workflows/backend.yml"><img alt="Backend CI" src="https://github.com/GhaylStack/ghayl-ai/actions/workflows/backend.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/GhaylStack/ghayl-ai/actions/workflows/frontend.yml"><img alt="Frontend CI" src="https://github.com/GhaylStack/ghayl-ai/actions/workflows/frontend.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/GhaylStack/ghayl-ai/actions/workflows/website.yml"><img alt="Website CI" src="https://github.com/GhaylStack/ghayl-ai/actions/workflows/website.yml/badge.svg?branch=main"></a>
</p>

<p align="center"><strong>English</strong> · <a href="README.ar.md">العربية</a> · <a href="https://github.com/GhaylStack/ghayl-ai/releases/tag/v1.0.0">Release v1.0.0</a> · <a href="START-HERE.en.md">Illustrated setup guide</a></p>

## Explore Ghayl AI

[![Ask Ghayl shows the retention period and cites version 1 of the records policy](branding/showcase/ask-en-dark.png)](branding/showcase/ask-en-dark.png)

<p align="center"><a href="branding/showcase/ask-en-light.png">Light theme</a> · <a href="website/assets/tour/workflow-en.png">Knowledge workflow</a> · <a href="website/assets/tour/audio-en.png">Saved transcript</a> · <a href="https://ghaylstack.github.io/ghayl-ai/en/#features">All features</a></p>

The Ask Ghayl screenshots show a simulated answer about a fictional policy. The workflow and transcript examples use sample data from an earlier build.

## What your team can do

| Task | How it works |
| --- | --- |
| [Build a library](https://ghaylstack.github.io/ghayl-ai/docs/en/knowledge/) | Paste text or add TXT, Markdown, DOCX and text PDFs to private collections. Grant access to specific members or the whole tenant. |
| [Find a passage](https://ghaylstack.github.io/ghayl-ai/docs/en/knowledge/#section-2) | Choose word, semantic or hybrid search. Word search works even when the model services are offline. |
| [Ask, summarize or extract](https://ghaylstack.github.io/ghayl-ai/docs/en/knowledge/#section-3) | Ask a complete question and inspect the citations. Select one document to summarize it or extract fields within the 24,000-character limit. |
| [Review sources](docs/features/source-approval.md) | The owner submits a version and a different authorized reviewer decides. Editing the document creates a new version that needs its own review. |
| [Read scans and recordings](https://ghaylstack.github.io/ghayl-ai/docs/en/processing/) | Optional local tools read printed Arabic and English pages or turn an uploaded recording into a searchable transcript with timestamps. |
| [Repeat a workflow](https://ghaylstack.github.io/ghayl-ai/docs/en/automation/) | Preview and manually run up to eight steps. Import or update documents from an approved local folder. Check results in run history. |

### From question to source

In this fictional policy, the retention period begins when a file closes. Ask how long to keep the records, then check the citation for **both the duration and the start date**. If the policy never names an approver, a question about who approves disposal should get no answer.

![Example from a private policy to a checked seven-year retention clause](branding/showcase/ai-journey.svg)

## Architecture

![Library, Ask Ghayl and workflows use an ASP.NET Core 11 API with PostgreSQL, local Qwen models and optional media tools](branding/showcase/ai-architecture.svg)

The API checks the tenant, collection permissions and document version before and after generation. It checks again when you open a citation or your private history. Replacing or deleting a source or revoking access hides dependent answers. Each new question uses current documents, so restate follow-ups in full.

PostgreSQL stores extracted text, versions and history. Keep original files and recordings separately. [Versioned search index](docs/features/knowledge-versioned-index.md) · [Access rules](https://ghaylstack.github.io/ghayl-ai/docs/en/security/)

## Run locally · v1.0.0

[Download the source package](https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/ghayl-ai-1.0.0.tar.gz) · [SHA256SUMS](https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/SHA256SUMS)

The verified installation runs on Linux x86-64. Use .NET SDK 11.0.101, PostgreSQL 18.7, Node.js 24 with npm, Python 3.11+ and a compatible local llama.cpp server. Follow the [setup guide](START-HERE.en.md) to check the archive, create a separate database and set `DatabaseOptions__ConnectionString` privately. Replace the server path below and run from the extracted directory.

```sh
python3 scripts/prepare-local.py --skip-media
python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server
```

Open [Ghayl AI](http://localhost:5174) and sign in to tenant `root` as `admin@root.com`. Get `DEMO_PASSWORD` from the private file `deploy/local/.env` and change it at first sign-in. Use `--seed-demo` only with a disposable database. Keep this development launcher on loopback.

<details>
<summary>Model downloads, hardware and optional tools</summary>

Preparation verifies the SHA-256 of [Qwen3.5-4B Q4_K_M](https://huggingface.co/unsloth/Qwen3.5-4B-GGUF) and [Qwen3 Embedding 0.6B Q8_0](https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF). The weights alone use about 3.38 GB of disk. The measured CUDA profile used `--chat-gpu-layers 99`, one generation slot and CPU embeddings. Performance varies by host.

Check each service under **Model & services**. Scans require Tesseract, language data and Poppler for PDF pages. Transcription requires whisper.cpp and a multilingual Whisper model. Compare names and figures with the original recording. Translation is disabled by default. SharePoint, Drive, mail and ERP adapters use simulated data only.

</details>

## Release checks

In the [v1.0.0 evaluation](docs/release-scope.md), the local API completed 50 requests on a fixed synthetic set. The top five search results included the required passages for **40/40** answerable questions. Reviewers found **38/40** answers complete and supported by those passages. The assistant correctly declined **10/10** questions without evidence. Check the cited text for exceptions and dates.

## Documentation and community

| I want to… | Go to |
| --- | --- |
| Start or troubleshoot | [Local quickstart](https://ghaylstack.github.io/ghayl-ai/docs/en/quickstart/) · [Upgrade and restore](START-HERE.en.md#upgrade-and-restore) |
| Understand the system | [Handbook](https://ghaylstack.github.io/ghayl-ai/docs/en/) · [Libraries](docs/libraries.md) · [Limitations](KNOWN-LIMITATIONS.md) |
| Prepare a deployment | [Production guide](deploy/production/README.md) · [Change history](CHANGELOG.md) |
| Report a problem | [Issues](https://github.com/GhaylStack/ghayl-ai/issues) · [Security reports](SECURITY.md) |

Ghayl AI was built from GhaylStack 1.0.1 and runs independently. [MIT license](LICENSE) · [NOTICE](NOTICE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Image credits](website/assets/credits.txt). Downloaded components carry their own licenses.
