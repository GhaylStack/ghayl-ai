# Third-party notices

The root LICENSE applies to the original starter and to GhaylStack contributions for which the project holds the rights. The original copyright and MIT permission notice remain in that file. Dependency publishers retain their rights. Repackaging libraries, browser binaries, typefaces or container layers carries the terms of those particular components.

## Components shipped in the source tree

- The original starter code and contributions are covered by the notices in [LICENSE](LICENSE).
- Tajawal font, the Tajawal Project Authors. Keep the SIL Open Font License with the mobile font files and embedded report fonts. See [Tajawal font license](licenses/Tajawal-OFL.txt).
- Mobile navigation icons retain the upstream notices included with the assets. See [navigation icon license](licenses/mobile-navigation-LICENSE).
- The web clients bundle Tajawal and use Lucide icons from the npm lockfiles. The default HTML requests Figtree, Outfit and JetBrains Mono from Google Fonts. Keep the Lucide notices alongside distributed builds.
- The geometric G and its supplied application variants identify GhaylStack. The code license grants no separate trademark rights. Monetary values in Omani rial use the ISO code OMR.

## Dependencies installed by developers

[NuGet inventory](licenses/nuget-licenses.csv) records project relationships, package versions, expressions and package-relative license filenames. [npm inventory](licenses/npm-licenses.csv) records each locked occurrence, including development-only dependencies. [Legacy NuGet evidence](licenses/legacy-licenses.json) lists sources checked when package metadata lacks a modern license declaration. File-based declarations refer to the license in the corresponding package.

Microsoft.NETCore.Platforms 1.1.0 and NETStandard.Library 1.6.1 each include the Microsoft .NET Library License and ThirdPartyNotices.txt in their original NuGet archives. The former supplies a runtime identifier graph and the latter is a metapackage. Both are restored separately by NuGet. Retain the package terms and follow their distribution conditions when redistributing these components with an application. [Platforms package notices](licenses/packages/Microsoft.NETCore.Platforms/1.1.0/) · [NETStandard package notices](licenses/packages/NETStandard.Library/1.6.1/).

PDF uses Microsoft.Playwright and its matching Chromium installation. The Microsoft.Playwright .NET binding declares MIT. Its bundled JavaScript driver uses Apache-2.0. Preserve those notices and the browser's own license and component credits when distributing an image or browser. Chromium contains multiple third-party components with their own licenses. [Playwright license](https://github.com/microsoft/playwright/blob/main/LICENSE) · [Chromium licenses](https://www.chromium.org/developers/how-tos/credits/).

Docker configuration references third-party images. They are downloaded separately. Review their image and OS-package notices before mirroring them. PostgreSQL uses the PostgreSQL license, Valkey uses BSD-3-Clause and RustFS source uses Apache-2.0. RedisInsight is a development sidecar with separate Redis terms. Cloud SDKs, container runtimes, Android SDK tools and Apple's toolchain have their own distribution and service terms. The source distribution does not include those tools or their images.


## Local knowledge, OCR and recording transcription

The Knowledge, document-revision and Automation services are application code covered by the project notices. Saved workflows and local-folder connectors use the existing .NET/EF/Knowledge services; they do not introduce a separately licensed agent engine or enable an external connector service. Native tools and downloaded model assets retain their own notices:

| Component | Role and provenance | License / retained notice |
| --- | --- | --- |
| llama.cpp | Local generation and embedding runtime; the supplied runtime remains b12977, source commit `1579b02545274244eb159d204218d8dfab37baf0` | [Upstream MIT license](https://github.com/ggml-org/llama.cpp/blob/1579b02545274244eb159d204218d8dfab37baf0/LICENSE). |
| Qwen3-4B-Instruct-2507 | Current generation model; the selected Q4_K_M GGUF is published by Unsloth and is identified separately from the original Qwen weights | [Original model Apache-2.0 license](licenses/models/Qwen3-4B-Instruct-2507/LICENSE) and [pinned origin/conversion metadata](validation/generation-model-metadata.json). |
| multilingual E5-base | Current retrieval model; original intfloat model and separately identified keisuke-miyako GGUF conversion | The original model card declares MIT. The conversion repository supplies no separate LICENSE or SPDX declaration; preserve this distinction in the [provenance note](licenses/models/multilingual-e5-base/README.md) and [metadata](validation/embedding-model-metadata.json). |
| Tesseract | Local recognition of printed image text | [Upstream Apache-2.0 license](https://github.com/tesseract-ocr/tesseract/blob/main/LICENSE). Preserve the notices of the exact installed package and its native dependencies. |
| tessdata_fast `ara` and `eng` | OCR language files pinned to revision `87416418657359cb625c412a48b6e1d6d41c29bd`; file hashes are recorded in [OCR documentation](docs/features/ocr.md#pinned-language-files-used-for-validation) | [Apache-2.0 at the pinned revision](https://github.com/tesseract-ocr/tessdata_fast/blob/87416418657359cb625c412a48b6e1d6d41c29bd/LICENSE). |
| Poppler / pdftoppm | Native rendering of scanned PDF pages before OCR; invoked as a separate CLI | GPL component. Preserve the license files, dependency notices and applicable corresponding-source provisions of the exact distributed native package. [Official project](https://poppler.freedesktop.org/) and [source/license tree](https://cgit.freedesktop.org/poppler/poppler/tree/). |
| whisper.cpp | Local transcription CLI v1.9.6, commit `96ec4d9823e9d0211944172da35f9f29134af990` | [Retained MIT license](licenses/runtime/whisper.cpp/LICENSE); [pinned source and archive metadata](validation/meeting-model-metadata.json). |
| Whisper base multilingual | Original OpenAI Whisper model under MIT; selected `ggml-base.bin` conversion from `ggerganov/whisper.cpp` revision `5359861c739e955e79d9a303bcbc70fb988958b1` | [Retained original MIT license](licenses/models/whisper-base/LICENSE); the converted file's size, SHA-256 and source revision are in [meeting metadata](validation/meeting-model-metadata.json). |
| FFmpeg | Optional local conversion of uploaded recording formats | The project's base license is LGPL-2.1-or-later; optional GPL components can make the resulting FFmpeg build GPL. Identify the exact build and dependencies rather than assigning all FFmpeg packages one license. [Official licensing explanation](https://ffmpeg.org/legal.html). |

Model weights, OCR language files, native executables and the short `jfk.wav` runtime fixture are acquired during preparation rather than committed as binaries in this source tree. The fixture's provenance and checksum are recorded in [meeting metadata](validation/meeting-model-metadata.json); a single English sample is not an Arabic transcription-quality certification. Repackaged deployment images can contain these tools and assets and must preserve their applicable notices and source-distribution provisions. Invoking a program as a separate process does not replace its license with the application's MIT license.

The native OCR versions recorded in the isolated fixture run were Tesseract 5.5.0 and Poppler 26.05.0. These are observed test versions, not a claim that every distribution installs the same package builds. See [OCR](docs/features/ocr.md), [Meetings](docs/features/meetings.md) and the [library inventory](docs/libraries.md) for scope, preparation and validation status.

## Package-specific terms

[Packaged license files](licenses/packages/) preserve notices for dependencies whose NuGet metadata points to a file. Hangfire offers LGPL v3 or later alongside a separate commercial licensing option. Organizations choosing LGPL must meet its notice, library modification and redistribution requirements when distributing binaries. Microsoft.Data.SqlClient.SNI.runtime and Microsoft.Identity.Client.NativeInterop use Microsoft-specific terms. SQLite itself is public domain. The Sonar C# analyzer used at build time has the Sonar Source-Available License with restrictions on competing products. It is not a runtime service of the application. Read each package's own license before redistributing its binaries.

The RedisInsight 3.10.2 source license includes the Server Side Public License. Review RedisInsight's terms separately for hosted services and redistribution. The GhaylStack source kit contains the development sidecar reference, not a RedisInsight image. [Versioned RedisInsight license](https://github.com/redis/RedisInsight/blob/3.10.2/LICENSE).

The PostgreSQL image build recompiles the upstream gosu 1.20 privilege-drop helper with a patched Go toolchain. Source code and module dependencies are fetched at build time. The resulting image retains their license texts under /usr/share/doc/ghaylstack-gosu/. [gosu source and license](https://github.com/tianon/gosu/tree/29b939aa5bd4dc588af765b8248f6e39150d2565).

## Dependency choices

Finbuckle.MultiTenant 10.2.0 is Apache-2.0. The two EF Core adapters are compiled from [attributed source with local compatibility changes](src/ThirdParty/Finbuckle/PROVENANCE.md). Keep the [license](src/ThirdParty/Finbuckle/LICENSE) and modification notices with redistributed copies. The remaining three tenant packages use the official 10.2.0 binaries. Version 11 of the published binaries has an Open Source Maintenance Fee license for qualifying revenue-generating use. This kit stays on the Apache-licensed line. See the [10.2.0 package](https://www.nuget.org/packages/Finbuckle.MultiTenant/10.2.0) and the [11.0.0 package license](https://www.nuget.org/packages/Finbuckle.MultiTenant/11.0.0/License).

The Terraform CLI is optional. HashiCorp distributes its current CLI under BUSL-1.1 with an additional use grant. Review [HashiCorp licensing](https://www.hashicorp.com/en/license) before using it in a competing hosted offering. Running this kit locally requires no paid NuGet or npm subscription. Cloud resources, store distribution and optional hosted services may have separate charges.

The source kit uses Playwright for PDF rendering and does not depend on QuestPDF. Mailpit is a development mail sink. See its [MIT license](https://github.com/axllent/mailpit/blob/develop/LICENSE). Check image-layer notices separately. Keep the attribution and applicable source offers for redistributed MPL components. Review the individual package files flagged in the inventories before shipping binaries. The supplied showcase and brand artwork are separate from third-party library licenses.
