# Embedding resilience · استقرار البحث الدلالي

## Provider response handling

The existing 1 MiB response-body cap is enforced before JSON parsing. An advertised oversized Content-Length is rejected without reading the body; unknown-length responses read at most one byte beyond the limit to detect overflow. For model listing/status, an oversized response or interrupted body read reports the embedding service as unavailable (false). For tokenization and vector requests, these failures return the existing localized unavailable/oversized error rather than leaking transport details. Caller cancellation continues to propagate. Vector shape, normalization, token limits, model identity and authorization rules are unchanged.

## Whole retrieval deadline

`Knowledge:Retrieval:SemanticTimeoutSeconds` defaults to 180 seconds, valid range 1–600. Override it before starting the host with `Knowledge__Retrieval__SemanticTimeoutSeconds`. Semantic and hybrid retrieval now share a linked deadline across candidate authorization, database reads, embedding calls, ranking and final citation access checks. Expiry fails the operation explicitly with HTTP 503; it does not return a partially ranked result or silently fall back to lexical. A caller's cancellation is not converted into a service timeout. Explicit lexical search is independent of this setting. Previously cached authorized vectors may still be reused on a later request; newly returned citations still require current access.

The deadline is cooperative, not a guarantee that a remote provider stops processing. The proposed 180-second default is an engineering choice, not a benchmark result. On a cold large corpus, deadline failures are possible; tune from measured hardware and workload or choose smaller collections. The change does not modify generation quality, add persistent indexing, or bound concurrent retrieval across API processes.

## Verification before integration

Run `dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj --filter "FullyQualifiedName~EmbeddingTransportBoundaryTests|FullyQualifiedName~SemanticRetrievalTests|FullyQualifiedName~LocalEmbeddingClientTests|FullyQualifiedName~Qwen3EmbeddingClientTests"`, then the full Knowledge and Automation suites. Exercise the actual status endpoint with an interrupted and oversized provider body, and full semantic/hybrid retrieval with the pinned embedding model, including the 50-question evaluation, cold and warm latency, and explicit lexical search after timeout.

Seventeen new xUnit cases are staged: twelve transport cases and five semantic deadline/configuration/cancellation cases. These tests are not executed in the editing session. No new runtime, accuracy, capacity or production-readiness claim is made.
