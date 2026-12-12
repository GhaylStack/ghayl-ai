# Changelog

## Ghayl AI v1.0.0 (unreleased)

[Installation and recovery](START-HERE.en.md) · [التثبيت والاستعادة](START-HERE.md) · [Scope and evidence](docs/release-scope.md)

* Scope permission caches to the tenant and subject. Recheck current private file and source permissions when saving messages, answers or recording revisions.
* Tie institutional reviews to the original source revision and an independent authorized reviewer. Preserve concurrent transcript edits. Keep Arabic recording translation disabled by default.
* Reconcile native installation with local model placement and initial sign-in. Keep model weights, recordings and operator configuration out of the distribution.
* Add staged knowledge indexing, controlled activation and rollback. Ask the local model to preserve the complete applicable provision and check named scope.

يشمل هذا الإصدار عزل صلاحيات المؤسسات والمرفقات، واعتماد إصدار محدد من المصدر، وحماية تعديلات التفريغ المتزامنة، وبناء الفهرس وتفعيله والتراجع عنه. تتحقق تعليمات التشغيل من ملفات النماذج المنفصلة وتوضح حدود الخدمات الاختيارية.


* Check current tenant and file access when serving protected bytes from local or S3 storage. Remove Chat's fallback to unverified historical attachment URLs.
* Order Knowledge source updates and revocations against saved answer finalization in PostgreSQL, and recheck the source revision for dependent workflow steps.
* Add a dependency graph to the Arabic and English workflow builder with branches for completed and refused steps. Existing saved sequences keep their execution order.

## Template 1.0.1 and GhaylAI.CLI 1.0.0

* Create projects with `g new MyCompany`. A named project uses the default web and Aspire options. Run `g new` for interactive choices. The CLI refuses nonempty directories.
* Remove the obsolete local tool dependency and refresh package, editor and deployment defaults. Existing Terraform users should retain their registry, region and image names until they explicitly migrate.
* Keep original copyright and license notices in LICENSE. Mobile remains experimental.

## Upstream template 1.0.0

First release of the server, Admin, Dashboard and the .NET project template. The optional Android and iOS client remains experimental. See [supported configurations](KNOWN-LIMITATIONS.md).

The local stack builds PostgreSQL 18.7 from source-controlled instructions. Aspire allocates storage endpoints and captures development mail locally. The template accepts ghaylai and retains ghayl. Review volume names before moving existing data.

* Update the starter to the stable .NET 11 SDK and runtime, EF Core 11 and Aspire 17. Keep Finbuckle on the Apache-licensed 10.2 line.
* Use an independent data volume and development-secret identifier for local development. Generated projects receive their own resource prefix and secret identifier.
* Retain the reviewed PostgreSQL 18.7 image after reproducing lost chat search matches on 19.0.
* Replace prerelease EF and Redis instrumentation with command tracing based on public EF diagnostics and the Redis profiler.


* Resolve webhook details across validated pages, including subscriptions beyond the first page.
* Generate invoice PDFs with the sandboxed Chromium engine used by reporting.
* Display the Omani rial with the ISO code OMR.

* Updated the development RedisInsight sidecar to 3.10.2 after scanning the pinned images.
- Pin the tested PostgreSQL and pgAdmin maintenance images in AppHost to reduce known vulnerabilities.
* Reuse sandboxed Chromium across independent print contexts, fix Arabic notification action sizing on Android, make RedisInsight opt-in, and rebuild the PostgreSQL privilege helper with a patched toolchain.
- Pin the reviewed PostgreSQL 18.7 Alpine preview image, separate its data volume, and require explicit local opt-in for administration tools. Document migration and the time-limited Expo build-tool assessment.
