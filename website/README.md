# Ghayl AI website and documentation

This directory is a standalone, public-content candidate for **GhaylStack/ghayl-ai-site**, served under **`/ghayl-ai-site/`**. It contains the product site and seven practical documentation topics, each with complete Arabic and English HTML. It does not contain the private application source, configuration secrets, evaluation corpus or model weights.

**The website is not published. Application acceptance has not passed at the recorded checkpoint.** Publication requires passing the release checks and explicit owner approval of the full application source SHA, full site candidate SHA, release version and publication destination. The current `assets/release.json` has `publicationAllowed: false` and no accepted application release. There is no active deployment workflow.

## Structure

| Path | Purpose |
| --- | --- |
| `content/{ar,en}/*.json` | Editable, paired article blocks: headings, paragraphs, lists, tables, code and links |
| `content/source-map.json` | Exact reviewed application source commit and relevant private file paths |
| `scripts/generate.py` | Standard-library Python generator and homepage composition |
| `scripts/validate.py` | Local links, assets, locale structure, search data and release contract checks |
| `scripts/test_validate.py` | Negative/contract tests for the publication guard |
| `scripts/test-search.cjs` | Shipped search logic with a small DOM substitute; no browser/layout claim |
| `ar/`, `en/` | Independently readable localized homepages |
| `docs/{ar,en}/` | Localized topic indexes and seven articles per language |
| `docs/search-{ar,en}.json` | Generated full-text search indexes |
| `index.html`, `docs/index.html` | Language-selecting entries with static bilingual fallback links |
| `docs/*.html` | Earlier topic addresses preserved as localized recovery entries |
| `404.html` | Bilingual recovery page; preserves the project base on unknown deep URLs |
| `assets/site.css`, `assets/site.js` | Local presentation and progressive enhancements |
| `assets/release.json` | Publication state and eventual pinned public release evidence |
| `assets/fonts/OFL.txt` | License for the locally served Tajawal font |

The topics are local setup, knowledge and sources, scans and meetings, roles and access, workflows and connectors, local models, and validation and limits. The scope follows Ghayl AI; it does not copy GhaylStack's larger handbook topic count.

The article HTML is complete without JavaScript. JavaScript adds local full-text search, code copying, theme preference, mobile menu interaction and language-aware entry redirects. Language links are real links to the same topic. No package installation, analytics, external font request, hosted search or third-party browser runtime is required.

## Build and check

Use Python 3.11 or newer. Run from the application checkout:

```sh
python3 website/scripts/generate.py
python3 website/scripts/validate.py --source-root .
python3 website/scripts/test_validate.py
node --check website/assets/site.js
node website/scripts/test-search.cjs
```

Node is only used by the optional JavaScript syntax/behavior checks; it is not needed to generate or serve the site. The generator reads only the public files inside `website/`. `--source-root .` performs read-only Git object lookups for the source-map commit. It does not build, run or expose the application. In a separate site checkout, omit that flag:

```sh
python3 scripts/generate.py
python3 scripts/validate.py
```

Ordinary static validation can pass while publication remains **BLOCKED**. It checks the website, not the application's model quality, API, database or browser journey. External link destinations are reported but not fetched. Browser interaction and visual layout need a separate review; the DOM substitute is not a substitute for that review.

Do not edit generated HTML or search indexes directly. Edit both locale content files and regenerate. Pair block types and code examples, retain material conditions when translating, and keep original commands in their technical reading direction. Raw article text is HTML-escaped by the generator. A screenshot's language must match its actual contents.

## Preview at the project base

From the application checkout, a quick root preview is:

```sh
python3 -m http.server 8000 --directory website
```

Open `/ar/`, `/en/`, `/docs/ar/` and `/docs/en/` on that server. To check the real Pages project prefix, copy **only `website/`** into a disposable preview parent as a directory named `ghayl-ai-site`, serve that parent, and open `http://localhost:8000/ghayl-ai-site/`. Check `404.html` under that base as well: it uses the configured project-root URLs so an unknown nested URL cannot break its recovery links or styles.

Review a short and long article in both themes and languages, keyboard navigation, small-screen tables/code, search results and the empty/error states. Open an article with JavaScript disabled. The screenshot placeholder remains labelled until an actual capture with appropriate provenance is added; it must not be represented as a successful product run.

## Source and release identity

`content/source-map.json` identifies the application source reviewed for this content. The repository is private, so rendered source file names are **references for authorized maintainers**, not public download links. A source reference is not a passed test result. If public source links are ever appropriate, `publicPinnedBase` must point at the exact full source commit and `visibility` must be `public`; do not link readers to an inaccessible private source page as if it were downloadable.

The release identity is **`applicationSourceCommit`**, the source tested by the actual application runs. It is intentionally not required to equal the current Git HEAD: recording reports, updating documentation or exporting the separate site can create later commits without invalidating the tested source. Keep that identity consistent in the release record, acceptance summary, source map and screenshot provenance. If application code changes, rerun the affected acceptance scope and update the identity deliberately.

The public acceptance summary must be independently curated from the executed reports. Publish only its necessary facts and scrub credentials, private document text, raw model requests, local filesystem paths and evaluation gold data. Store the curated files under `evidence/` and pin their exact SHA-256. Copying the private application's entire `validation/` directory is not an export procedure.

## Publication guard

Run this as the mandatory final check before any export is published:

```sh
python3 website/scripts/validate.py --require-release
```

It currently exits **1**, intentionally. It exits **0** only when the supplied, pinned records meet all of these conditions:

- `publicationAllowed` is `true`, `stage` is `release`, and a release version plus full `applicationSourceCommit` are present.
- The curated acceptance summary uses the same source identity and has `result: PASS`.
- Evaluation records **50 planned, attempted and completed cases**, zero request errors, zero cleanup errors, zero access violations, and `functionalAccess: PASS`.
- Retrieval is at least **36/40**, strict factual review at least **36/40**, and correct abstention at least **9/10**. Citation validity cannot replace factual review. The strict review describes its method and cites a separately retained artifact.
- Build, migrations, access boundaries, the real API features and the real combined UI journey have passing evidence. The API features explicitly cover knowledge, OCR, meetings and automation.
- Every advertised installation has passing evidence. The report must also include `r3Gates.G01` through `r3Gates.G15`. Each record carries `status: PASS`, the tested `applicationSourceCommit` and an `evidence` path to a hash-verified, public-safe artifact. G12 covers production deployment and restore. G16 checks the deployed revision after explicit approval and publication.
- The completed evaluation records zero request errors, cleanup errors, access violations and citation violations. The full private R3 ledger and the owner's approval remain part of the approval process.
- Real Arabic and English UI captures have matching source identity, content review, file hashes and accurate descriptions. The generated homepages contain no screenshot placeholders.

This is a record/consistency guard, not an execution engine or external certification. It cannot prove a factual review is correct merely because a JSON field says `PASS`. The application owner must retain the underlying executed evidence and perform the stated content review. It neither requires nor claims 100% model accuracy or production certification.

### Record shape

`assets/release.json` starts closed. When actual evidence is ready, populate these fields:

```json
{
  "schemaVersion": 1,
  "product": "Ghayl AI",
  "projectBase": "/ghayl-ai-site/",
  "stage": "release",
  "applicationRelease": {
    "version": "<reviewed-release-version>",
    "applicationSourceCommit": "<40-hex-tested-application-source-commit>"
  },
  "supportedInstallations": ["native"],
  "acceptanceReport": {
    "path": "evidence/release-acceptance.json",
    "sha256": "<sha256-of-the-curated-summary>"
  },
  "verifiedUiCaptures": [],
  "publicationAllowed": false
}
```

This example is deliberately incomplete and cannot pass publication validation. Capture entries require `path` under `assets/captures/`, `sha256`, `language` (`ar` or `en`), `description`, `reviewed: true` and the same `applicationSourceCommit`.

The acceptance file has this contract:

| Field | Required content |
| --- | --- |
| `schemaVersion`, `result`, `applicationSourceCommit` | `1`, `PASS`, and the tested source identity |
| `artifacts` | List of site-relative `evidence/` paths with SHA-256; the summary cannot cite itself as execution proof |
| `evaluation` | `planned`, `attempted`, `completed`, `requestErrors`, `cleanupErrors`, `accessViolations`, `functionalAccess`, and `evidence` identifying a pinned artifact |
| `evaluation.retrieval`, `evaluation.abstention` | Independent `{ "passed": number, "total": number }` measurements |
| `evaluation.factualStrict` | `passed`, `total`, `basis: "answer_and_cited_text_review"`, explicit `method`, and its separate pinned `evidence` path |
| `gates` | `build`, `migrations`, `accessBoundaries`, `apiFeatures`, `liveUi`, each with `status`, executed `scope` and pinned `evidence` path |
| `gates.apiFeatures.features` | `knowledge`, `ocr`, `meetings`, `automation`, each recording its actual status |
| `installations` | Actual per-profile status and evidence for each advertised installation |
| `r3Gates` | Executed pre-publication gate results G01 through G15 on the tested application revision with pinned evidence for each |

A native pass does not imply a container pass. Fifty attempted questions do not imply fifty completed answers. A timeout does not count as a correct refusal. Keep agent-assisted content reviews identified as such rather than calling them independent human certification.

## Export and deployment

After the application's documented gates and final public-content review have passed, regenerate and validate the site, including `--require-release`. Prepare the export from this directory and record its full site candidate SHA. Before publication, obtain explicit owner approval of that SHA, the full application source SHA, the release version and the destination. Preserve local fonts and notices. Do not include the application Git history, environment, source tree, corpus, user data, runtime binaries or models.

There is intentionally no active Pages workflow in this private application snapshot. The eventual site can use a reviewed static-root Pages source, as GhaylStack does, or a deployment workflow that runs this guard before uploading only the site artifact. Neither option is activated by these scripts. Ordinary application CI should run static validation without `--require-release`; readiness for publication is a separate gate.

After the authorized deployment, verify the actual deployed revision, both homepages, a deep article in each language, search, an old topic URL and an unknown route. Report publication only after those observations. The files here provide no claim that the public URL is already live.
