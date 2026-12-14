# Ghayl AI website and documentation

GitHub Pages serves the static project site for **GhaylStack/ghayl-ai** under **`/ghayl-ai/`**. The two homepages, seven guides per language, local search, older topic addresses and bilingual 404 page work from a standalone export of this directory. Each article is readable without JavaScript. Local scripts add theme preferences, search and language-aware redirects. Tajawal and its OFL license ship under `assets/fonts/`.

## Build and check

Use Python 3.11 or later. From the application checkout, run the following checks. Node is only needed for the JavaScript checks.

```sh
python3 website/scripts/generate.py
python3 website/scripts/validate.py --source-root .
python3 website/scripts/test_validate.py
node --check website/assets/site.js
node --check website/assets/transcript.js
node website/scripts/test-search.cjs
node website/scripts/test-motion.cjs
node website/scripts/test-walk.cjs
```

The product tour combines a fictional policy example and two older live captures in each language. The nine feature links target specific handbook sections. The home page obtains its evaluation counts from the validated release record. Global search and the handbook share a local index. The header link opens the handbook when dialog support is absent. Check the guide links whenever you reorder headings.

The homepage transcript exercise uses five fictional passages, including the decision at 01:14 from the meeting demo. It ships no recording. To change the exercise, update both languages of `transcript_example()` and check the corresponding `minutes` example in `experience.py`. With JavaScript off, all passages remain visible. Searching the example is independent of the [dashboard reader](../docs/features/transcript-review.md).

Use **Compare the two versions** to move the marker across elapsed years. At year seven only the first fictional period has ended. The exercise makes no disposal decision. Drag across the illustrated waveform, or move between its timestamps with the arrow keys. The timeline stays chronological in both languages. The source download and checksum appear together only when the release record passes validation.

يعرض تمرين التفريغ خمسة مقاطع افتراضية، بينها القرار عند 01:14 في مثال الاجتماع، دون ملف صوتي. عند تعديله راجع نصوص اللغتين ومثال `minutes` في `experience.py`. تظهر المقاطع كاملة عند تعطيل JavaScript. يعمل التمرين بصورة مستقلة عن [قارئ التفريغ في لوحة التحكم](../docs/features/transcript-review.md#ar).

اختر **قارن بين الإصدارين** وحرّك المؤشّر لتغيير عدد السنوات منذ إغلاق الملف. بعد سبع سنوات تنتهي المدة الأولى وحدها. لا يمنح التمرين إذنًا بالإتلاف. اسحب على الرسم الموجي أو استخدم الأسهم للتنقّل بين التوقيتات. يسير الزمن من اليسار إلى اليمين في اللغتين. يظهر رابط تنزيل المصدر مع بصمته بعد اجتياز سجل الإصدار فحوص التحقّق.

The homepage uses native radio controls to compare a fictional policy, an amendment and a question the policy cannot answer. It runs without JavaScript or a model. With the dashboard dependencies and Playwright Chromium installed, run `node clients/dashboard/node_modules/playwright/cli.js test website/scripts/test-proof.spec.cjs --browser chromium` from the repository root to check the generated pages, keyboard navigation and demo links.

تتيح الصفحة الرئيسية مقارنة سياسة افتراضية وتعديلها وسؤال لا يجيب عنه النص. يعمل المثال دون تشغيل نموذج أو جافاسكربت. يتحقّق اختبار المتصفح من اختيار المثال بلوحة المفاتيح والوصول إلى التمرين المطابق في اللغتين.

Edit paired blocks in `content/ar/` and `content/en/` and regenerate. Keep commands identical in both languages. The generator writes the homepages, documentation, fallback pages and full-text search indexes. The validator checks local links, HTML structure, language pairs, search data and source paths. It reports external URLs without fetching them. Check links to the published package and release independently.

For local preview, copy the site export into a directory named `ghayl-ai` under an otherwise empty parent. Run `python3 -m http.server 8000 --bind 127.0.0.1` from that parent. Open `http://127.0.0.1:8000/ghayl-ai/`. Check the language switch on a deep article, search in both languages, theme switching and the recovery links on `404.html`.

## Source and release identity

`content/source-map.json` pins the reviewed application revision. `--source-root .` checks each referenced file at that Git object. The tested application commit can differ from a later site, evidence or documentation commit. Recheck any changed behavior and record its actual scope. For public source links, set `visibility` to `public` and `publicPinnedBase` to `https://github.com/GhaylStack/ghayl-ai/blob/<40-hex-commit>/` using that same reviewed commit. The private configuration renders file names without exposing repository links.

`assets/release.json` controls the download links and measured release results. With an incomplete or rejected record the generator omits the links, disables indexing and labels the earlier measurement. The accepted record uses these values.

| Field | Value |
| --- | --- |
| schemaVersion, product, projectBase | `1`, `Ghayl AI`, `/ghayl-ai/` |
| stage, publicationAllowed | `release`, `true` after verifying the release information |
| applicationRelease | `version` such as `v1.0.0` and `applicationSourceCommit` with the full tested commit |
| supportedInstallations | Include only verified profiles from `native` and `compose` |
| acceptanceReport | `path` under `evidence/` plus the file's exact lowercase `sha256` |
| verifiedUiCaptures | Optional list, empty by default |

For v1.0.0, the generated release links target the GitHub tag `v1.0.0` and assets `ghayl-ai-1.0.0.tar.gz` and `SHA256SUMS`. Check that all three exist before deploying the site.

### Public-safe results

Retain private receipts separately. Under `evidence/`, include only reviewed summaries stripped of credentials, user data, local paths, raw requests, recordings and answer keys. Compute hashes from the exact exported bytes. The acceptance summary uses this contract.

| Field | Required content |
| --- | --- |
| schemaVersion, result, applicationSourceCommit | `1`, `PASS` and the same tested application revision |
| artifacts | List of site-relative `evidence/` paths and SHA-256 values. Do not cite the summary itself. |
| evaluation | `planned`, `attempted` and `completed` each 50. `requestErrors`, `cleanupErrors`, `accessViolations` and `citationViolations` each zero. `functionalAccess` must be `PASS`. Set `evidence` to a pinned artifact path. |
| evaluation.retrieval, evaluation.abstention | Record `passed` and `total`. Minimums are 36/40 and 9/10 respectively. |
| evaluation.factualStrict | At least 36/40 with `passed`, `total`, `basis` set to `answer_and_cited_text_review`, the review `method` and a separate pinned `evidence` path. |
| gates | `build`, `migrations`, `accessBoundaries`, `apiFeatures`, `liveUi` with `status`, executed `scope` and pinned `evidence` for each. The UI entry covers actual functional use. |
| gates.apiFeatures.features | Actual status of `knowledge`, `ocr`, `meetings` and `automation` |
| installations | A passing result and pinned evidence for each advertised profile |

Record unavailable environments as deferred and exclude them from advertised support. Keep observed failures visible. Historical checklists, capture counts and access to a private runner do not determine acceptance. If a reviewed product capture is included, supply its `path` under `assets/captures/`, `sha256`, `language` (`ar` or `en`), `description`, `reviewed` set to `true` and matching `applicationSourceCommit`. The default panel uses the project logo.

## Export for Pages

Regenerate after updating the release records. Check the candidate from the application checkout.

```sh
python3 website/scripts/generate.py
python3 website/scripts/validate.py --source-root . --require-release
```

These checks validate the website and its records. They do not execute application tests or certify the underlying factual review. The test fixtures stay in temporary directories.

Export only the reviewed static tree with `.nojekyll`, `404.html`, `index.html`, `ar/`, `en/`, `docs/`, `content/`, `assets/` and the sanitized `evidence/` directory. Keep the application, Git metadata, private test reports, scripts, environment files and weights outside the Pages artifact. Recheck the exported bytes with `python3 website/scripts/validate.py --site-root /path/to/export --source-root . --require-release`. After deployment, verify the live project base, both homepages, release links, a deep article in each language, search, an older topic URL and an unknown route before reporting publication.
