#nullable enable

using System.Globalization;
using System.Net;
using GhaylAI.Framework.Core.Exceptions;
using GhaylAI.Modules.Knowledge.Localization;

namespace GhaylAI.Modules.Knowledge.Services;

// Each operation binds a literal resource key, even when it matches the fallback text.
internal static class KnowledgeFaults
{
    // Bad request
    internal static CustomException CollectionMemberLimit() =>
        new CustomException(
            "A collection may grant access to at most 100 individual users.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("A collection may grant access to at most 100 individual users.");

    internal static CustomException ConversationScope() =>
        new CustomException(
            "A conversation keeps its original collection scope. Start a new conversation to change scope.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "A conversation keeps its original collection scope. Start a new conversation to change scope.");

    internal static CustomException EmbeddingChunkLimit() =>
        new CustomException("A document chunk exceeds the local embedding window limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("A document chunk exceeds the local embedding window limit.");

    internal static CustomException RecipientUnavailable() =>
        new CustomException("An access recipient is unavailable in this institution.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("An access recipient is unavailable in this institution.");

    internal static CustomException ExpectedDocumentVersion() =>
        new CustomException(
            "An expected document version requires a document and a positive version number.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "An expected document version requires a document and a positive version number.");

    internal static CustomException AnimatedImage() =>
        new CustomException("Animated images are not supported by local OCR.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Animated images are not supported by local OCR.");

    internal static CustomException RecordingLanguage() =>
        new CustomException("Choose Arabic, English, or automatic language detection.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Choose Arabic, English, or automatic language detection.");

    internal static CustomException DocumentRequired() =>
        new CustomException(
            "Choose a document for summarization or structured extraction.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Choose a document for summarization or structured extraction.");

    internal static CustomException AudioFormat() =>
        new CustomException("Choose a supported audio file format.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Choose a supported audio file format.");

    internal static CustomException ReviewDecision() =>
        new CustomException("Choose approve, reject or revoke.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Choose approve, reject or revoke.");

    internal static CustomException ExtractionLimit() =>
        new CustomException("Document text exceeds the configured extraction limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Document text exceeds the configured extraction limit.");

    internal static CustomException DocumentId() =>
        new CustomException("DocumentId must be a UUID.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("DocumentId must be a UUID.");

    internal static CustomException ExpectedVersion() =>
        new CustomException("ExpectedVersion must be a positive integer.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("ExpectedVersion must be a positive integer.");

    internal static CustomException ResultLimit() =>
        new CustomException("Limit must be between 1 and 10.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Limit must be between 1 and 10.");

    internal static CustomException NoReadableText() =>
        new CustomException(
            "Local OCR found no readable text on a scanned page or image.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Local OCR found no readable text on a scanned page or image.");

    internal static CustomException OcrDisabled() =>
        new CustomException(
            "Local OCR is disabled. Enable it to upload images or scanned PDF pages.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Local OCR is disabled. Enable it to upload images or scanned PDF pages.");

    internal static CustomException OcrTextLimit() =>
        new CustomException("Local OCR output exceeds the configured extraction limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Local OCR output exceeds the configured extraction limit.");

    internal static CustomException NoSpeech() =>
        new CustomException("No speech was transcribed from this recording.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("No speech was transcribed from this recording.");

    internal static CustomException PrivateImport() =>
        new CustomException(
            "Private imports require a collection revision and create a new document.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Private imports require a collection revision and create a new document.");

    internal static CustomException RetrievalMode() =>
        new CustomException("Retrieval mode must be lexical, semantic or hybrid.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Retrieval mode must be lexical, semantic or hybrid.");

    internal static CustomException TranslationSource() =>
        new CustomException(
            "Select Arabic as the source language for recorded translation.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Select Arabic as the source language for recorded translation.");

    internal static CustomException IndexProfileSelection() =>
        new CustomException("Select the primary or candidate index profile.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Select the primary or candidate index profile.");

    internal static CustomException UploadFormat() =>
        new CustomException(
            "Supported files are UTF-8 TXT, Markdown, DOCX, PDF, PNG and JPEG. Images and scanned pages require local OCR.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "Supported files are UTF-8 TXT, Markdown, DOCX, PDF, PNG and JPEG. Images and scanned pages require local OCR.");

    internal static CustomException TaskOrLanguage() =>
        new CustomException(
            "Task must be answer, summarize or extract; language must be ar or en.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Task must be answer, summarize or extract; language must be ar or en.");

    internal static CustomException TextEncoding() =>
        new CustomException("Text files must use UTF-8 encoding.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Text files must use UTF-8 encoding.");

    internal static CustomException DocxXmlLimit() =>
        new CustomException("The DOCX XML exceeds the extraction limits.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The DOCX XML exceeds the extraction limits.");

    internal static CustomException DocxArchiveLimit() =>
        new CustomException("The DOCX archive exceeds the extraction limits.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The DOCX archive exceeds the extraction limits.");

    internal static CustomException DocxArchive() =>
        new CustomException("The DOCX archive is invalid.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The DOCX archive is invalid.");

    internal static CustomException DocxXml() =>
        new CustomException("The DOCX document XML is invalid.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The DOCX document XML is invalid.");

    internal static CustomException DocxBody() =>
        new CustomException("The DOCX document has no text body.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The DOCX document has no text body.");

    internal static CustomException OcrPageLimit() =>
        new CustomException("The PDF exceeds the configured OCR page limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The PDF exceeds the configured OCR page limit.");

    internal static CustomException PdfPageLimit() =>
        new CustomException("The PDF exceeds the configured page limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The PDF exceeds the configured page limit.");

    internal static CustomException PdfFormat() =>
        new CustomException("The PDF format is invalid or unsupported.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The PDF format is invalid or unsupported.");

    internal static CustomException PdfEncrypted() =>
        new CustomException("The PDF is encrypted. Upload an accessible text PDF.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The PDF is encrypted. Upload an accessible text PDF.");

    internal static CustomException PdfPageRender() =>
        new CustomException("The PDF page could not be rendered for local OCR.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The PDF page could not be rendered for local OCR.");

    internal static CustomException PdfPageDimensions() =>
        new CustomException(
            "The PDF page dimensions are invalid or exceed the OCR limit.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The PDF page dimensions are invalid or exceed the OCR limit.");

    internal static CustomException AudioDuration() =>
        new CustomException("The audio exceeds the configured duration limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The audio exceeds the configured duration limit.");

    internal static CustomException AudioFile() =>
        new CustomException("The audio file is malformed or truncated.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The audio file is malformed or truncated.");

    internal static CustomException AudioDecoder() =>
        new CustomException(
            "The audio file is malformed or unsupported by the local decoder.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The audio file is malformed or unsupported by the local decoder.");

    internal static CustomException AudioOutputLimit() =>
        new CustomException("The audio tool output exceeds the configured limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The audio tool output exceeds the configured limit.");

    internal static CustomException AudioFormLimit() =>
        new CustomException(
            "The audio upload form is malformed or exceeds its size limit.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The audio upload form is malformed or exceeds its size limit.");

    internal static CustomException AudioForm() =>
        new CustomException("The audio upload form is malformed.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The audio upload form is malformed.");

    internal static CustomException DetectedLanguage() =>
        new CustomException(
            "The detected language is not the requested Arabic or English language.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The detected language is not the requested Arabic or English language.");

    internal static CustomException DocumentSize() =>
        new CustomException("The document exceeds the upload size limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The document exceeds the upload size limit.");

    internal static CustomException EmptyDocument() =>
        new CustomException("The document is empty.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The document is empty.");

    internal static CustomException FileRequired() =>
        new CustomException("The file field is required.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The file field is required.");

    internal static CustomException OcrImageRead() =>
        new CustomException("The image could not be read by local OCR.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The image could not be read by local OCR.");

    internal static CustomException OcrImageDimensions() =>
        new CustomException(
            "The image exceeds the configured OCR dimension or pixel limit.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The image exceeds the configured OCR dimension or pixel limit.");

    internal static CustomException EmbeddingQuestionLimit() =>
        new CustomException(
            "The question exceeds the embedding token limit. Use a shorter, focused question.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "The question exceeds the embedding token limit. Use a shorter, focused question.");

    internal static CustomException OcrRenderedFileLimit() =>
        new CustomException("The rendered OCR page exceeds the configured file limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The rendered OCR page exceeds the configured file limit.");

    internal static CustomException TranslationTarget() =>
        new CustomException(
            "The supported recording translation target is English (en).",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The supported recording translation target is English (en).");

    internal static CustomException TranscriptLimit() =>
        new CustomException(
            "The transcript exceeds the configured segment or text limit.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The transcript exceeds the configured segment or text limit.");

    internal static CustomException ImageFormat() =>
        new CustomException("The uploaded image is not a supported PNG or JPEG.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("The uploaded image is not a supported PNG or JPEG.");

    internal static CustomException DocumentContextLimit() =>
        new CustomException(
            "This document exceeds the full-document context limit. Ask a focused question using collection search.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "This document exceeds the full-document context limit. Ask a focused question using collection search.");

    internal static CustomException DocxFormat() =>
        new CustomException("This file is not a DOCX document.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("This file is not a DOCX document.");

    internal static CustomException LexicalCapacity() =>
        new CustomException(
            "This local lexical index is too large for a single request. Choose a smaller collection.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "This local lexical index is too large for a single request. Choose a smaller collection.");

    internal static CustomException SemanticCapacity() =>
        new CustomException(
            "This local semantic index is too large for a single request. Choose a smaller collection.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "This local semantic index is too large for a single request. Choose a smaller collection.");

    internal static CustomException MultipartRequired() =>
        new CustomException("Upload a multipart form with a file field.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Upload a multipart form with a file field.");

    internal static CustomException AudioUpload() =>
        new CustomException("Upload one audio file within the configured size limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Upload one audio file within the configured size limit.");

    internal static CustomException FileUpload() =>
        new CustomException("Upload one file within the configured size limit.", [], HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Upload one file within the configured size limit.");

    internal static CustomException WaveFormat() =>
        new CustomException(
            "Use a valid PCM 16-bit mono 16 kHz WAV file, or enable local ffmpeg conversion.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "Use a valid PCM 16-bit mono 16 kHz WAV file, or enable local ffmpeg conversion.");

    internal static CustomException VisibilityOrDescription() =>
        new CustomException(
            "Visibility must be private or tenant; the description may contain at most 2000 characters.",
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>(
                "Visibility must be private or tenant; the description may contain at most 2000 characters.");

    // Conflict
    internal static CustomException IndexBatchAlreadyRunning() =>
        new CustomException(
            "An index batch is already running on this application instance.",
            [],
            HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("An index batch is already running on this application instance.");

    internal static CustomException PrivateCollectionMismatch() =>
        new CustomException(
            "Choose an unchanged private collection with no shared members.",
            [],
            HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Choose an unchanged private collection with no shared members.");

    internal static CustomException PendingStagedIndex() =>
        new CustomException("Finish or cancel the existing staged index first.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Finish or cancel the existing staged index first.");

    internal static CustomException SourceNotApproved() =>
        new CustomException("Only an approved source can be revoked.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Only an approved source can be revoked.");

    internal static CustomException InactiveGenerationLimit() =>
        new CustomException("Prune an inactive generation before starting another build.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Prune an inactive generation before starting another build.");

    internal static CustomException PreviousGenerationRequired() =>
        new CustomException("Select a previously active generation.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Select a previously active generation.");

    internal static CustomException StagedGenerationRequired() =>
        new CustomException("Select a staged generation.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Select a staged generation.");

    internal static CustomException SourceSubmissionRequired() =>
        new CustomException("Submit this source version before reviewing it.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("Submit this source version before reviewing it.");

    internal static CustomException ActiveIndexRemoval() =>
        new CustomException("The active index cannot be removed.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The active index cannot be removed.");

    internal static CustomException ActiveIndexChanged() =>
        new CustomException(
            "The active index changed. Reload its status before switching.",
            [],
            HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The active index changed. Reload its status before switching.");

    internal static CustomException CollectionChanged() =>
        new CustomException(
            "The collection changed. Reload it before saving access changes.",
            [],
            HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The collection changed. Reload it before saving access changes.");

    internal static CustomException DocumentChanged() =>
        new CustomException(
            "The document changed while it was being replaced. Reload it and retry.",
            [],
            HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The document changed while it was being replaced. Reload it and retry.");

    internal static CustomException IndexProfileChanged() =>
        new CustomException("The index profile changed. Refresh status before staging.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The index profile changed. Refresh status before staging.");

    internal static CustomException ReviewContentChanged() =>
        new CustomException("The reviewed content no longer matches this source.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The reviewed content no longer matches this source.");

    internal static CustomException CorpusLimit() =>
        new CustomException("The tenant corpus exceeds the supported durable index size.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("The tenant corpus exceeds the supported durable index size.");

    internal static CustomException GenerationCoverage() =>
        new CustomException("This generation does not cover the current corpus.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("This generation does not cover the current corpus.");

    internal static CustomException FinalDecisionExists() =>
        new CustomException("This source version already has a final review decision.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("This source version already has a final review decision.");

    internal static CustomException SourceVersionChanged() =>
        new CustomException("This source version has changed. Reopen the current source.", [], HttpStatusCode.Conflict)
            .Localized<KnowledgeResources>("This source version has changed. Reopen the current source.");

    // Service unavailable
    internal static CustomException IndexProfileSettings() =>
        new CustomException(
            "An index profile needs a loopback model endpoint and a pinned artifact alias.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "An index profile needs a loopback model endpoint and a pinned artifact alias.");

    internal static CustomException RecordingBusy() =>
        new CustomException(
            "Another recording is being transcribed. Retry when it finishes.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("Another recording is being transcribed. Retry when it finishes.");

    internal static CustomException AudioConverter() =>
        new CustomException(
            "Install local ffmpeg to transcribe this audio format, or upload PCM 16-bit mono 16 kHz WAV.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "Install local ffmpeg to transcribe this audio format, or upload PCM 16-bit mono 16 kHz WAV.");

    internal static CustomException OcrTools() =>
        new CustomException(
            "Local OCR is unavailable. Check the configured tools and language data in the service status.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "Local OCR is unavailable. Check the configured tools and language data in the service status.");

    internal static CustomException OcrStorage() =>
        new CustomException("Local OCR temporary storage is unavailable.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("Local OCR temporary storage is unavailable.");

    internal static CustomException OcrTimeout() =>
        new CustomException(
            "Local OCR timed out. Try fewer pages or a smaller image.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("Local OCR timed out. Try fewer pages or a smaller image.");

    internal static CustomException AudioProcessingLimit() =>
        new CustomException(
            "Local audio processing exceeded its time or output limit. Use a shorter recording.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "Local audio processing exceeded its time or output limit. Use a shorter recording.");

    internal static CustomException TranscriptionService() =>
        new CustomException(
            "Local transcription is unavailable. Check meeting status and install the configured tool and model.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "Local transcription is unavailable. Check meeting status and install the configured tool and model.");

    internal static CustomException TranslationDisabled() =>
        new CustomException(
            "Recorded translation is disabled by the administrator.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("Recorded translation is disabled by the administrator.");

    internal static CustomException TranslationModel() =>
        new CustomException(
            "Recorded translation requires a multilingual Whisper model.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("Recorded translation requires a multilingual Whisper model.");

    internal static CustomException AudioCleanup() =>
        new CustomException(
            "Temporary audio cleanup failed. Contact the administrator.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("Temporary audio cleanup failed. Contact the administrator.");

    internal static CustomException QwenWindow() =>
        new CustomException(
            "The Qwen3 embedding token window configuration is invalid.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The Qwen3 embedding token window configuration is invalid.");

    internal static CustomException ActiveIndexProfile() =>
        new CustomException("The active index profile is unavailable.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The active index profile is unavailable.");

    internal static CustomException ProfileGenerationMismatch() =>
        new CustomException(
            "The configured embedding profiles do not match the active index generation.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The configured embedding profiles do not match the active index generation.");

    internal static CustomException EmptyVector() =>
        new CustomException("The embedding service returned an empty vector.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The embedding service returned an empty vector.");

    internal static CustomException VectorDimensions() =>
        new CustomException(
            "The embedding service returned inconsistent vector dimensions.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The embedding service returned inconsistent vector dimensions.");

    internal static CustomException VectorValues() =>
        new CustomException(
            "The embedding service returned invalid vector values.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The embedding service returned invalid vector values.");

    internal static CustomException NoPassageVectors() =>
        new CustomException("The embedding service returned no passage vectors.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The embedding service returned no passage vectors.");

    internal static CustomException IndexBatchTimeout() =>
        new CustomException(
            "The index batch timed out. Use status to verify progress before retrying.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The index batch timed out. Use status to verify progress before retrying.");

    internal static CustomException IndexPassageVector() =>
        new CustomException("The index contains an invalid passage vector.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The index contains an invalid passage vector.");

    internal static CustomException OcrProcessStop() =>
        new CustomException("The local OCR process could not be stopped.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local OCR process could not be stopped.");

    internal static CustomException OcrToolStart() =>
        new CustomException("The local OCR tool could not start.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local OCR tool could not start.");

    internal static CustomException OcrDependencies() =>
        new CustomException(
            "The local OCR tool is unavailable. Install the configured OCR dependencies.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local OCR tool is unavailable. Install the configured OCR dependencies.");

    internal static CustomException AudioProcessStop() =>
        new CustomException(
            "The local audio process did not stop within its termination limit. Contact the administrator.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local audio process did not stop within its termination limit. Contact the administrator.");

    internal static CustomException AudioToolStart() =>
        new CustomException(
            "The local audio tool could not be started. Check its installation.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local audio tool could not be started. Check its installation.");

    internal static CustomException AudioOutputMissing() =>
        new CustomException(
            "The local audio tool did not create a valid output file.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local audio tool did not create a valid output file.");

    internal static CustomException AudioToolFailure() =>
        new CustomException(
            "The local audio tool failed. Check the audio format and installed model.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local audio tool failed. Check the audio format and installed model.");

    internal static CustomException AudioModeMismatch() =>
        new CustomException(
            "The local audio tool returned a different processing mode.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local audio tool returned a different processing mode.");

    internal static CustomException EmbeddingConfiguration() =>
        new CustomException(
            "The local embedding configuration is invalid. Remote endpoints require explicit administrator configuration.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local embedding configuration is invalid. Remote endpoints require explicit administrator configuration.");

    internal static CustomException EmbeddingRequest() =>
        new CustomException(
            "The local embedding service could not complete this request. Select lexical search or restore the embedding service.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local embedding service could not complete this request. Select lexical search or restore the embedding service.");

    internal static CustomException EmbeddingService() =>
        new CustomException(
            "The local embedding service is unavailable. Select lexical search or start the configured embedding service.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local embedding service is unavailable. Select lexical search or start the configured embedding service.");

    internal static CustomException LocalEmptyVector() =>
        new CustomException(
            "The local embedding service returned an empty vector.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding service returned an empty vector.");

    internal static CustomException EmbeddingResponse() =>
        new CustomException(
            "The local embedding service returned an invalid response.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding service returned an invalid response.");

    internal static CustomException EmbeddingResponseLimit() =>
        new CustomException(
            "The local embedding service returned an oversized response.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding service returned an oversized response.");

    internal static CustomException LocalVectorValues() =>
        new CustomException(
            "The local embedding service returned invalid vector values.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding service returned invalid vector values.");

    internal static CustomException LocalVectorDimensions() =>
        new CustomException(
            "The local embedding service returned unexpected vector dimensions.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding service returned unexpected vector dimensions.");

    internal static CustomException EmbeddingTimeout() =>
        new CustomException(
            "The local embedding service timed out. Select lexical search or retry.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding service timed out. Select lexical search or retry.");

    internal static CustomException QwenTerminalToken() =>
        new CustomException(
            "The local embedding tokenizer does not match the Qwen3 terminal-token contract.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local embedding tokenizer does not match the Qwen3 terminal-token contract.");

    internal static CustomException E5Prefix() =>
        new CustomException(
            "The local embedding tokenizer does not support the configured E5 prefix.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding tokenizer does not support the configured E5 prefix.");

    internal static CustomException TokenizerResponse() =>
        new CustomException(
            "The local embedding tokenizer returned an invalid response.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding tokenizer returned an invalid response.");

    internal static CustomException TokenizerTokens() =>
        new CustomException(
            "The local embedding tokenizer returned invalid tokens.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local embedding tokenizer returned invalid tokens.");

    internal static CustomException ModelConfiguration() =>
        new CustomException(
            "The local model configuration is invalid. Remote endpoints require explicit administrator configuration.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local model configuration is invalid. Remote endpoints require explicit administrator configuration.");

    internal static CustomException ModelRequest() =>
        new CustomException("The local model could not complete this request.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local model could not complete this request.");

    internal static CustomException ModelBusy() =>
        new CustomException(
            "The local model is busy. Try again shortly; document search remains available.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local model is busy. Try again shortly; document search remains available.");

    internal static CustomException ModelService() =>
        new CustomException(
            "The local model is unavailable. Start the configured model service; document search remains available.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The local model is unavailable. Start the configured model service; document search remains available.");

    internal static CustomException EmptyModelResponse() =>
        new CustomException("The local model returned an empty response.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local model returned an empty response.");

    internal static CustomException ModelResponse() =>
        new CustomException("The local model returned an invalid response.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local model returned an invalid response.");

    internal static CustomException ModelTimeout() =>
        new CustomException(
            "The local model timed out. Document search remains available.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The local model timed out. Document search remains available.");

    internal static CustomException PinnedProfile() =>
        new CustomException("The pinned embedding profile is unavailable.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The pinned embedding profile is unavailable.");

    internal static CustomException SemanticConfiguration() =>
        new CustomException("The semantic retrieval configuration is invalid.", [], HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The semantic retrieval configuration is invalid.");

    internal static CustomException SemanticTimeout() =>
        new CustomException(
            "The semantic search timed out. Select a smaller collection, use lexical search, or retry.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>(
                "The semantic search timed out. Select a smaller collection, use lexical search, or retry.");

    internal static CustomException TranscriptionJson() =>
        new CustomException(
            "The transcription tool returned invalid JSON output.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The transcription tool returned invalid JSON output.");

    internal static CustomException TranscriptionSegments() =>
        new CustomException(
            "The transcription tool returned invalid timestamps or text.",
            [],
            HttpStatusCode.ServiceUnavailable)
            .Localized<KnowledgeResources>("The transcription tool returned invalid timestamps or text.");

    // The resource template takes only the integer limit. The label stays in the fallback.
    internal static CustomException RequiredText(string field, int maxLength) =>
        new CustomException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{field} is required and must contain at most {maxLength} characters."),
            [],
            HttpStatusCode.BadRequest)
            .Localized<KnowledgeResources>("Knowledge.RequiredText", maxLength);
}
