<p align="center">
  <a href="https://ghaylstack.github.io/ghayl-ai/en/"><img src="branding/showcase/cover.svg" width="100%" alt="Ghayl AI — Ask your documents. Check the source."></a>
</p>

<p align="center"><strong>Ask a question in Arabic or English. Check the answer against the source.</strong><br>
Ghayl AI is a free, open-source workspace for searching documents and transcribing recordings on your own servers. Each citation opens the passage and document version behind the answer.</p>

<p align="center">
  <a href="https://ghaylstack.github.io/ghayl-ai/en/demo/"><strong>Try a sample question →</strong></a> ·
  <a href="https://github.com/GhaylStack/ghayl-ai/archive/refs/tags/v1.0.0.zip"><strong>Download tag ZIP · v1.0.0</strong></a> ·
  <a href="#run-locally"><strong>Run locally →</strong></a>
</p>

<p align="center">
  <a href="https://ghaylstack.github.io/ghayl-ai/en/start/">Step-by-step setup</a> ·
  <a href="https://ghaylstack.github.io/ghayl-ai/en/#tour">Product tour</a> ·
  <a href="https://ghaylstack.github.io/ghayl-ai/docs/en/">Developer handbook</a> ·
  <a href="https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/ghayl-ai-1.0.0.tar.gz">Release package (tar.gz)</a>
</p>

<p align="center">
  <a href="https://github.com/GhaylStack/ghayl-ai/actions/workflows/backend.yml"><img alt="Backend CI" src="https://github.com/GhaylStack/ghayl-ai/actions/workflows/backend.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/GhaylStack/ghayl-ai/actions/workflows/frontend.yml"><img alt="Frontend CI" src="https://github.com/GhaylStack/ghayl-ai/actions/workflows/frontend.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/GhaylStack/ghayl-ai/actions/workflows/website.yml"><img alt="Website CI" src="https://github.com/GhaylStack/ghayl-ai/actions/workflows/website.yml/badge.svg?branch=main"></a>
</p>

<p align="center"><strong>English</strong> · <a href="README.ar.md">العربية</a> · <a href="https://github.com/GhaylStack/ghayl-ai/releases/tag/v1.0.0">Release v1.0.0</a></p>

## Explore Ghayl AI

<p align="center">
  <a href="https://ghaylstack.github.io/ghayl-ai/en/demo/#retention">
    <picture>
      <source media="(prefers-color-scheme: dark)" srcset="branding/showcase/ask-en-dark.png"/>
      <img src="branding/showcase/ask-en-light.png" width="100%" alt="Ask Ghayl shows the retention period and cites version 1 of the records policy">
    </picture>
  </a>
</p>

<p align="center"><a href="branding/showcase/ask-en-light.png">Light theme</a> · <a href="branding/showcase/ask-en-dark.png">Dark theme</a> · <a href="website/assets/tour/workflow-en.png">Knowledge workflow</a> · <a href="website/assets/tour/audio-en.png">Saved transcript</a></p>

The demo and Ask Ghayl screenshots simulate a question about a fictional policy. The workflow and transcript use sample data from an earlier build.

### Try it in your browser

[Compare two policy versions](https://ghaylstack.github.io/ghayl-ai/en/#proof-change) seven years after a file closes. The first retention period ends, while the second has a year left. Then search the [sample meeting transcript](https://ghaylstack.github.io/ghayl-ai/en/#transcript) for “Thursday” and check what the team promised to deliver.

## What your team can do

| Task | How it works |
| --- | --- |
| [Build a library](https://ghaylstack.github.io/ghayl-ai/docs/en/knowledge/) | Paste text or add TXT, Markdown, DOCX and text PDFs to private collections. Grant access to specific members or the whole tenant. |
| [Find a passage](https://ghaylstack.github.io/ghayl-ai/docs/en/knowledge/#section-2) | Choose word, semantic or hybrid search. Word search works even when the model services are offline. |
| [Ask, summarize or extract](https://ghaylstack.github.io/ghayl-ai/docs/en/knowledge/#section-3) | Ask a complete question and inspect the citations. Select one document to summarize it or extract fields within the 24,000-character limit. |
| [Review sources](docs/features/source-approval.md) | The owner submits a version and a different authorized reviewer decides. Editing the document creates a new version that needs its own review. |
| [Read scans and recordings](https://ghaylstack.github.io/ghayl-ai/docs/en/processing/) | Optional local tools read printed Arabic and English pages or turn an uploaded recording into a searchable transcript with timestamps. |
| [Repeat a workflow](https://ghaylstack.github.io/ghayl-ai/docs/en/automation/) | Preview and manually run up to eight steps. Import or update documents from an approved local folder. Check results in run history. |

[Browse all features](https://ghaylstack.github.io/ghayl-ai/en/#features)

### From question to source

1. [How long should we keep records?](https://ghaylstack.github.io/ghayl-ai/en/demo/#retention) Open the citation and check both parts of the rule. The policy says **seven years from the date the file closes**.
2. [Who approves disposal?](https://ghaylstack.github.io/ghayl-ai/en/demo/#approval) The same policy names no approver. See how the assistant explains that the evidence is missing.

![Example from a private policy to a checked seven-year retention clause](branding/showcase/ai-journey.svg)

## Architecture

![Library, Ask Ghayl and workflows use an ASP.NET Core 11 API with PostgreSQL, local Qwen models and optional media tools](branding/showcase/ai-architecture.svg)

The API checks the tenant, collection permissions and document version before and after generation. It checks again when you open a citation or your private history. Replacing or deleting a source or revoking access hides dependent answers. Each new question uses current documents, so restate follow-ups in full.

PostgreSQL stores extracted text, versions and history. Keep original files and recordings separately. [Versioned search index](docs/features/knowledge-versioned-index.md) · [Access rules](https://ghaylstack.github.io/ghayl-ai/docs/en/security/)

[Explore the architecture](https://ghaylstack.github.io/ghayl-ai/en/#architecture) · [Technology ecosystem](https://ghaylstack.github.io/ghayl-ai/en/#technology)

<a id="run-locally"></a>

## Run locally · v1.0.0

[Setup options](https://ghaylstack.github.io/easy/?app=ai&lang=en#install)

**Using the ZIP?** GitHub generates it from tag v1.0.0. Extract it and start at step 2 in the project folder. For a download you can verify against the published checksum, use the tar.gz package below.

[Download the source package](https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/ghayl-ai-1.0.0.tar.gz) · [SHA256SUMS](https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/SHA256SUMS)

The tested setup uses **Linux x86-64**, Bash, .NET SDK 11.0.101, PostgreSQL 18.7, Node.js 24 with npm, Python 3.11+ and a compatible llama.cpp server. The two local models need about 3.38 GB of disk space. No paid AI key is required.

**1. Verify the download.** Save both files above in the same directory. Run these commands there and stop if verification fails. If you cloned the repository, skip to step 2 at the project root.

```bash
sha256sum -c SHA256SUMS &&
  tar -xzf ghayl-ai-1.0.0.tar.gz &&
  cd ghayl-ai-1.0.0
```

**2. Prepare and start.** Create a separate PostgreSQL database and a login that owns it. The [setup guide](START-HERE.en.md) shows the connection string format. The following commands download and verify the models, then prompt for the full path to your llama-server executable and your private PostgreSQL connection string.

```bash
(
  set -e
  python3 scripts/prepare-local.py --skip-media
  read -r -p 'Path to llama-server: ' server
  read -rs -p 'DatabaseOptions__ConnectionString: ' DatabaseOptions__ConnectionString
  echo
  export DatabaseOptions__ConnectionString
  python3 scripts/run-native.py --llama-server "$server"
)
```

**3. Check your first answer.** Open [Ghayl AI](http://localhost:5174) and sign in to tenant `root` as `admin@root.com`. Use `DEMO_PASSWORD` from your private `deploy/local/.env` file for the first sign-in, then change your password in the app.

In **Knowledge library**, create a private collection. Add a text document with the sentence “Keep records for seven years from the date the file is closed.” In **Ask Ghayl**, select the collection, ask when the retention period starts and open the citation to check the date.

Keep the development server on loopback. Press **Ctrl+C** to stop it. Use `--seed-demo` only with a disposable database.

<details>
<summary>Model downloads, hardware and optional tools</summary>

Preparation verifies the SHA-256 of [Qwen3.5-4B Q4_K_M](https://huggingface.co/unsloth/Qwen3.5-4B-GGUF) and [Qwen3 Embedding 0.6B Q8_0](https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF). The measured CUDA profile used `--chat-gpu-layers 99`, one generation slot and CPU embeddings. Performance varies by host.

Check each service under **Model & services**. Scans require Tesseract, language data and Poppler for PDF pages. Transcription requires whisper.cpp and a multilingual Whisper model. Compare names and figures with the original recording. Translation is disabled by default. Background adapters for SharePoint, Drive, mail and ERP still use simulated data. This checkout also includes a [manual text importer for Google Drive, OneDrive and SharePoint](docs/features/cloud-import.md#import-one-cloud-document). It creates an independent private copy with no automatic synchronization.

</details>

**Development features outside v1.0.0** · [Command line](docs/CLI.md) · [Read the surrounding passage](docs/features/citation-context.md) · [Find a decision in a transcript](docs/features/transcript-review.md)

## Release checks

The [v1.0.0 evaluation](docs/release-scope.md) used 50 fixed, synthetic questions against the local API.

| What was checked | Result |
| --- | --- |
| All required passages appeared in the top five search results | **40/40** |
| Reviewers found the answer complete and supported by the cited text | **38/40** |
| The assistant declined questions without supporting evidence | **10/10** |

Check the cited text for exceptions and dates. [Evaluation details](https://ghaylstack.github.io/ghayl-ai/en/#results) · [Current CI runs](https://github.com/GhaylStack/ghayl-ai/actions)

## Documentation and community

| I want to… | Go to |
| --- | --- |
| Start or troubleshoot | [Local quickstart](https://ghaylstack.github.io/ghayl-ai/docs/en/quickstart/) · [Upgrade and restore](START-HERE.en.md#upgrade-and-restore) |
| Understand the system | [Handbook](https://ghaylstack.github.io/ghayl-ai/docs/en/) · [Libraries](docs/libraries.md) · [Limitations](KNOWN-LIMITATIONS.md) |
| Prepare a deployment | [Production guide](deploy/production/README.md) · [Change history](CHANGELOG.md) |
| Report a problem | [Issues](https://github.com/GhaylStack/ghayl-ai/issues) · [Security reports](SECURITY.md) |

Ghayl AI was built from [GhaylStack](https://github.com/GhaylStack/ghaylstack) 1.0.1 and runs independently. [MIT license](LICENSE) · [NOTICE](NOTICE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Image credits](website/assets/credits.txt). Downloaded components carry their own licenses.
