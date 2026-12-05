# Knowledge module

This independently hosted Ghayl AI module reuses Ghayl's authentication, tenant context, permission pipeline and `BaseDbContext`. It implements private knowledge collections, document ingestion, lexical retrieval, local-model answers, source excerpts and user-owned conversation history.

## Access contract

`KnowledgeAccess` requires an authenticated nonempty user ID and an exact match between the authenticated tenant claim and Finbuckle's current tenant. The HTTP caller supplies neither the authoritative tenant nor the acting user. Every persisted entity is tenant isolated by `BaseDbContext`; document/collection foreign keys include `TenantId`.

Permissions are `Permissions.Knowledge.Read`, `.Manage` and `.Ask`. These allow use of the feature; they never bypass collection ownership or access. Only the creator can change a collection or its documents. A private collection is readable by its owner and individually granted users. Tenant visibility allows authenticated users of the same institution. Individual recipients are checked through the existing tenant-scoped identity service before a grant is saved.

The SQL query limits readable documents before any chunk is loaded or scored. All evidence is checked again before and after generation. Source requests require current authorization and the exact current document version. Conversation reads revalidate every evidence dependency, including sources the model received but omitted from its citation list: a removed permission, replaced document or deleted source redacts that historical answer and all its quoted evidence. Responses use `Cache-Control: no-store`; there is no retrieval-result cache.

## Supported ingestion

- UTF-8 TXT and Markdown, preserving paragraph locators.
- DOCX, preserving paragraph and table-row locators. No page numbers are invented for a flow-based Word document.
- Searchable PDF through PdfPig, retaining page numbers. Pages containing images without extracted text are rejected as requiring OCR.

Upload and expanded archive sizes are bounded. DOCX XML prohibits DTDs and external entity resolution. Imported content is untrusted. Files are parsed in memory, and extracted source text is persisted within the institution's database. **This ingestion endpoint does not retain the original uploaded binary.** Source links reopen authorized extracted text rather than a public file URL.

`KnowledgeFilePolicy` registers the private `KnowledgeDocument` owner type with the existing Files module. It enforces document/collection access for separately managed attachments and never allows public visibility. Automatic original-file archival and OCR ingestion are not part of this version.

Replacement updates the same document identity, increments its version and atomically replaces its chunks. Previous chunks are deleted, so old citation URLs return 404 instead of silently substituting new evidence. Deletion removes documents/chunks through database cascades. Conversation records remain available to their owner, with unavailable source-derived output redacted when read.

Replacement, document deletion and collection deletion also erase copied answer text and citation quotes from dependent historical turns in the same database save. Only evidence identifiers remain to support the unavailable-source marker; unrelated turns remain intact. Knowledge endpoints use body-only audit suppression, preserving activity/status/timing without copying requests or responses. Every Knowledge entity implements the existing audit-exempt contract, preventing entity-change audits from retaining private document text, answers or metadata.

## Retrieval and generation

`IKnowledgeRetriever` is the replacement boundary for a later verified hybrid engine. The supplied implementation is **lexical**, with Arabic diacritic/hamza normalization and Arabic/Persian digit normalization for matching; original source text is retained unchanged. It is not a semantic embedding engine. An explicit candidate-size guard rejects an oversized scope instead of silently truncating to the first part of the index.

`LocalModelChatClient` implements `Microsoft.Extensions.AI.IChatClient`. It supports a configured local OpenAI-compatible server or Ollama. Loopback is the default, and a remote endpoint requires explicit administrator configuration. No paid account or hosted model is required. There is no autonomous tool execution.

Answers require evidence, JSON output and citations referring to supplied source numbers. Missing evidence refuses before invoking a model. Invalid source numbers, missing citation markers, HTML and external links are rejected. These checks validate citation structure and current access; they are not a proof that a model's prose is semantically entailed by its citations. Arabic and English answer-quality evaluation remains necessary for any chosen model.

Every question uses freshly authorized current evidence. Previous assistant text is not used as evidence, preventing old conversation context from reintroducing revoked or obsolete content. This means the current implementation expects self-contained questions rather than implicit conversational follow-ups.

Summarization and extraction require an explicit authorized `documentId` and accept the complete document only within the configured context budget. They do not quietly summarize the first portion of an oversized document.

## Runtime settings

```json
{
  "Knowledge": {
    "MaxUploadBytes": 8388608,
    "MaxExtractedCharacters": 500000,
    "MaxDocumentPages": 100,
    "Generation": {
      "Provider": "OpenAICompatible",
      "Endpoint": "http://127.0.0.1:8099/v1",
      "Model": "ghayl-local",
      "TimeoutSeconds": 120,
      "MaxOutputTokens": 1200,
      "AllowRemoteEndpoint": false
    }
  }
}
```

For Ollama use `Provider=Ollama`, a model installed in that server, and an endpoint such as `http://127.0.0.1:11434`. Optional authentication belongs in an environment secret rather than source control. Model unavailability is returned honestly as 503, while uploads and lexical search remain usable.

The module exposes `KnowledgeDbContext` and `KnowledgeDbInitializer`; host and migrator wiring belong to the application composition root. `Knowledge.Tests` exercises access, revocation, tenant isolation, replacement/deletion, history redaction, refusal, document parser boundaries and local model HTTP behavior. Successful execution is recorded by the application validation report, not implied by the presence of these test files.

