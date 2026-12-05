# Local Arabic and English OCR

Ghayl AI can extract printed text from PNG/JPEG uploads and image-only PDF pages using locally installed Tesseract and Poppler. Extraction makes no external OCR requests. Language data must be installed before processing documents. There are no OCR API keys or paid per-page services.

## Actual behavior

`DocumentExtractor` continues to use PdfPig for embedded PDF text. A PDF page with no readable embedded text and at least one image is rendered individually by `pdftoppm`, then recognized by Tesseract. A mixed PDF keeps its existing text and original page order. Blank pages without images are skipped. This automatic mode does not overwrite an existing PDF text layer or attempt handwriting recognition.

PNG and JPEG images become page 1. Scanned PDF chunks retain the original PDF page number. Source sections include `OCR (ara+eng)` so readers can distinguish recognized text from embedded text. Text is divided into the existing bounded knowledge chunks and passes through the existing tenant, collection, revision and citation rules.

The upload endpoint still requires collection management permission before extraction and rechecks it before persistence. No separate public OCR endpoint or shared text/vector cache is introduced. Only extracted text is persisted. Each OCR job uses a generated private temporary directory; input and raster files are removed after success, failure or cancellation. User filenames and document text never become command fragments or diagnostic log messages.

## Configuration

The options class defaults `Enabled` to `false`, preserving installations that have not installed native dependencies. A prepared deployment can enable it:

```json
{
  "Knowledge": {
    "Ocr": {
      "Enabled": true,
      "TesseractPath": "tesseract",
      "PdfToPpmPath": "pdftoppm",
      "TessdataDirectory": null,
      "Languages": ["ara", "eng"],
      "MaxPages": 20,
      "Dpi": 200,
      "MaxImageDimension": 6000,
      "MaxImagePixels": 16000000,
      "MaxRasterBytes": 33554432,
      "TimeoutSeconds": 120,
      "PageTimeoutSeconds": 30,
      "MaxConcurrentJobs": 1
    }
  }
}
```

`TessdataDirectory=null` uses the installed Tesseract language directory. An explicit directory is passed as a separate `--tessdata-dir` argument. Supported configured language codes are `ara` and `eng`; a deployment may select either or both. All selected language files must be present. Missing Arabic data is reported as unavailable when Arabic is selected, without quietly substituting English.

`MaxUploadBytes`, `MaxExtractedCharacters` and `MaxDocumentPages` continue to apply. `Ocr.MaxPages` bounds only the scanned pages requiring OCR within that overall PDF limit. PNG/JPEG headers are checked before native decoding; excessive dimensions, pixels and animated PNGs are rejected. PDF physical dimensions are bounded and raster size is reduced to fit the configured dimension/pixel limits. Raster output size is monitored while the renderer runs and verified before recognition. The total recognized text is bounded across scanned pages.

Jobs are serialized by default. Every native child uses one OpenMP thread. The document timeout includes queueing and page processing; the page timeout covers rendering and recognition together. Capability probes have a separate five-second limit and their result is cached for 30 seconds. Cancellation or a limit failure terminates the process tree; shutdown has a bounded grace period. These are application resource limits, not an operating-system sandbox for native parsers.

## Capability status

The authorized `GET /api/v1/knowledge/status` response adds an optional `ocr` object:

```json
{
  "ocr": {
    "enabled": true,
    "imagesAvailable": true,
    "scannedPdfAvailable": true,
    "languages": ["ara", "eng"],
    "reason": null
  }
}
```

`supportedFormats` includes `png`, `jpg` and `jpeg` only when image OCR is available. PDF remains listed for its existing embedded-text capability. A missing PDF renderer leaves image OCR available and sets `scannedPdfAvailable=false`.

| Reason | Meaning |
| --- | --- |
| `ocr_disabled` | OCR is disabled in configuration. |
| `invalid_configuration` | A tool/language/resource option is invalid. |
| `tesseract_unavailable` | The configured Tesseract tool did not pass its bounded probe. |
| `language_data_missing` | At least one selected language is missing; `languages` lists the selected languages actually found. |
| `pdf_renderer_unavailable` | Image OCR is ready, but the PDF renderer is unavailable. |

Unavailable tools yield a clear 503 for a requested OCR operation. Disabled OCR, unsupported images, extraction bounds and unrecognizable pages return a clear validation error. Empty or failed OCR output is never published as a successful document.

## Native installation and container integration

On a Debian/Ubuntu system, the package installation is:

```sh
apt-get update
apt-get install --no-install-recommends tesseract-ocr tesseract-ocr-ara tesseract-ocr-eng poppler-utils
tesseract --list-langs
pdftoppm -v
```

The language list must contain `ara` and `eng` before enabling the default configuration. For an offline installation, stage the packages and language files in advance; the application does not download them on startup or during upload.

For Compose, install those packages in the **API runtime image**, then set `Knowledge__Ocr__Enabled=true`. The OCR processes run inside that API container, under its existing non-root user. A writable private temporary area is needed; an ephemeral `/tmp` volume or tmpfs can be used. Native tools and language data should remain read-only. Set container resource limits according to the measured API/OCR workload, and keep OCR concurrency at one when sharing a host with local generation models. A chiseled runtime without a package manager needs a deliberately prepared image containing the native tools and their libraries.

No database migration is required. The deployment integration should also update the upload accept list from `supportedFormats` and display the optional OCR status; existing clients can ignore the added field.

### Pinned language files used for validation

Repository: [`tesseract-ocr/tessdata_fast`](https://github.com/tesseract-ocr/tessdata_fast), revision `87416418657359cb625c412a48b6e1d6d41c29bd`.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `ara.traineddata` | 1,432,056 | `e3206d3dc87fd50c24a0fb9f01838615911d25168f4e64415244b67d2bb3e729` |
| `eng.traineddata` | 4,113,088 | `7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2` |

The immutable download prefix is `https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/`. Verify the corresponding SHA-256 after staging each file. These files support the LSTM engine selected by `--oem 1`.

## Verification

Recorded verification on 2026-12-05: the Knowledge suite passed **117/117 tests, zero skipped**, with the native flag enabled, Tesseract 5.5.0, Poppler 26.05.0 and the pinned language files below. The three actual OCR fixture cases passed: Arabic PNG, English JPEG and a scanned PDF page. Build analyzers remained enabled. This is a functional fixture result, not a general document-accuracy guarantee.

Unit tests cover unavailable tools/languages, invalid configuration, forged image types, dimension and pixel limits, output limits, cancellation, temporary cleanup, mixed PDF provenance, MIME metadata, tenant isolation and permission changes during extraction. Controlled native process tests verify timeout and output-limit termination.

The opt-in `OcrNativeTests` execute the real tools on committed synthetic Arabic PNG, English JPEG and a PDF containing a scanned page alongside embedded text:

```sh
export GHAYL_OCR_NATIVE_TESTS=1
export GHAYL_OCR_TESSDATA=/absolute/path/to/pinned/tessdata
dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj -m:1 --disable-build-servers -p:UseSharedCompilation=false
```

Optional executable overrides are `GHAYL_OCR_TESSERACT` and `GHAYL_OCR_PDFTOPPM`. Without the opt-in flag, those three native fixture cases are reported as skipped, not presented as successful OCR validation.

The fixture generator, hashes and expected text are in `src/Tests/Knowledge.Tests/Fixtures/Ocr/`. The English fixture requires exact text; the Arabic fixture allows at most three character edits and also requires its stated quantity to remain recognizable. This small fixture check does not certify general OCR accuracy. Recognition can confuse characters even in clean printed Arabic; source review remains necessary, and OCR labels remain visible in citations. Text output does not preserve all table or form geometry.

## Dependencies and primary sources

| Component | Role | License / primary source |
| --- | --- | --- |
| Tesseract | Local image text recognition | [Apache-2.0 license](https://github.com/tesseract-ocr/tesseract/blob/main/LICENSE); [CLI usage](https://tesseract-ocr.github.io/tessdoc/Command-Line-Usage.html) |
| `tessdata_fast` Arabic/English | Installed language models | [Apache-2.0 at the pinned revision](https://github.com/tesseract-ocr/tessdata_fast/blob/87416418657359cb625c412a48b6e1d6d41c29bd/LICENSE) |
| Poppler `pdftoppm` | Render scanned PDF pages | [Official project](https://poppler.freedesktop.org/); [GPL license files and source](https://cgit.freedesktop.org/poppler/poppler/tree/) |

Poppler is invoked as a separate native CLI; the .NET module does not link its library. Retain the licenses/notices and corresponding source provisions of the exact native packages distributed in the deployment image. No new NuGet dependency is required by this feature.
