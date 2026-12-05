# Local generation admission · حماية سعة التوليد

The API now has a shared, process-wide generation admission limit, configured by `Knowledge:Generation:MaxConcurrentRequests` (default **1**, clamped to 1–4). This is deliberately aligned with the supplied single-slot local model. Configure `Knowledge__Generation__MaxConcurrentRequests` before starting the API if measured model capacity requires a larger number.

A busy model request receives a localized HTTP 503 immediately rather than adding an application-side queue. The permit covers the complete outbound response, including parsing, and is released in a finally block after success, provider failure or caller cancellation. The generation timeout, output limit, strict answer schema, authorization and citation checks are unchanged. The availability probe and ordinary document search do not take a generation permit. There is no implicit retry or silent fallback.

The limit counts in-flight application generation requests **per API process**, not per institution and not the provider's internal workers. Cancellation does not prove that a provider actually stopped inference; configure provider-side limits too. Multiple API replicas sharing one model need coordinated capacity control. This does not bound embedding calls, pre-generation retrieval, OCR, or audio transcription. It does not establish fairness, capacity under load or improved answer accuracy.

## Verification required before merge

Run `dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj --filter FullyQualifiedName~GenerationAdmissionTests`, then the complete Knowledge and Automation suites. Tests cover rejection across client instances, independent availability, cancellation and failure recovery, limits and actual host registration. Run real simultaneous asks through an isolated API and local model, verify rejection and recovery, and record model resource diagnostics. The code change and tests are staged for review; the .NET SDK and local model are not available in the editing session, so no test pass or runtime improvement is claimed.
