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


## Package-specific terms

[Packaged license files](licenses/packages/) preserve notices for dependencies whose NuGet metadata points to a file. Hangfire offers LGPL v3 or later alongside a separate commercial licensing option. Organizations choosing LGPL must meet its notice, library modification and redistribution requirements when distributing binaries. Microsoft.Data.SqlClient.SNI.runtime and Microsoft.Identity.Client.NativeInterop use Microsoft-specific terms. SQLite itself is public domain. The Sonar C# analyzer used at build time has the Sonar Source-Available License with restrictions on competing products. It is not a runtime service of the application. Read each package's own license before redistributing its binaries.

The RedisInsight 3.10.2 source license includes the Server Side Public License. Review RedisInsight's terms separately for hosted services and redistribution. The GhaylStack source kit contains the development sidecar reference, not a RedisInsight image. [Versioned RedisInsight license](https://github.com/redis/RedisInsight/blob/3.10.2/LICENSE).

The PostgreSQL image build recompiles the upstream gosu 1.20 privilege-drop helper with a patched Go toolchain. Source code and module dependencies are fetched at build time. The resulting image retains their license texts under /usr/share/doc/ghaylstack-gosu/. [gosu source and license](https://github.com/tianon/gosu/tree/29b939aa5bd4dc588af765b8248f6e39150d2565).

## Dependency choices

Finbuckle.MultiTenant 10.2.0 is Apache-2.0. The two EF Core adapters are compiled from [attributed source with local compatibility changes](src/ThirdParty/Finbuckle/PROVENANCE.md). Keep the [license](src/ThirdParty/Finbuckle/LICENSE) and modification notices with redistributed copies. The remaining three tenant packages use the official 10.2.0 binaries. Version 11 of the published binaries has an Open Source Maintenance Fee license for qualifying revenue-generating use. This kit stays on the Apache-licensed line. See the [10.2.0 package](https://www.nuget.org/packages/Finbuckle.MultiTenant/10.2.0) and the [11.0.0 package license](https://www.nuget.org/packages/Finbuckle.MultiTenant/11.0.0/License).

The Terraform CLI is optional. HashiCorp distributes its current CLI under BUSL-1.1 with an additional use grant. Review [HashiCorp licensing](https://www.hashicorp.com/en/license) before using it in a competing hosted offering. Running this kit locally requires no paid NuGet or npm subscription. Cloud resources, store distribution and optional hosted services may have separate charges.

The source kit uses Playwright for PDF rendering and does not depend on QuestPDF. Mailpit is a development mail sink. See its [MIT license](https://github.com/axllent/mailpit/blob/develop/LICENSE). Check image-layer notices separately. Keep the attribution and applicable source offers for redistributed MPL components. Review the individual package files flagged in the inventories before shipping binaries. The supplied showcase and brand artwork are separate from third-party library licenses.
