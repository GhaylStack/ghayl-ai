#!/usr/bin/env python3
"""Generate the standalone site from public-only content, using the Python standard library."""
from __future__ import annotations

from hashlib import sha256
from html import escape
from functools import lru_cache
from validate import release_errors
from experience import render_experiences
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
LANG = "ar"
PAGES = [
    ("quickstart", "Local quickstart", "التشغيل المحلي"),
    ("knowledge", "Knowledge and sources", "المعرفة والمصادر"),
    ("processing", "Scans and meetings", "المسح والاجتماعات"),
    ("security", "Roles and access", "الأدوار والصلاحيات"),
    ("automation", "Workflows and connectors", "المسارات والموصلات"),
    ("models", "Local models", "النماذج المحلية"),
    ("validation", "Validation and limits", "التحقق والحدود"),
]
ICONS = {
    "chat": '<path d="M20 14a4 4 0 0 1-4 4H9l-6 4V6a3 3 0 0 1 3-3h11a3 3 0 0 1 3 3zM7 8h9M7 12h5"/>',
    "extract": '<path d="M4 7V3h4m8 0h4v4m0 10v4h-4m-8 0H4v-4M7 9h10M7 13h6m-6 4h4"/>',
    "folder": '<path d="M3 18V5a1 1 0 0 1 1-1h5l2 3h9a1 1 0 0 1 1 1v10a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2zM3 10h18"/>',
    "audio": '<path d="M2 10v4m4-8v12m4-15v18m4-14v10m4-12v14m4-10v6"/>',
    "bolt": '<path d="M14 2 4 14h7l-1 8 10-12h-7z"/>',
    "layers": '<path d="M2 7l10-5 10 5-10 5zM2 12l10 5 10-5M2 17l10 5 10-5"/>',

    "library": '<path d="M4 4h6v16H4zM14 4h6v16h-6zM7 7v2m10-2v2M7 16v1m10-1v1"/>',
    "search": '<circle cx="10.5" cy="10.5" r="6.5"/><path d="m16 16 5 5"/>',
    "source": '<path d="M6 3h8l4 4v14H6zM14 3v5h4M9 12h6m-6 4h6"/>',
    "shield": '<path d="m12 3 8 3v6c0 5-8 9-8 9s-8-4-8-9V6zM8 12l3 3 5-6"/>',
    "workflow": '<rect x="3" y="3" width="6" height="6" rx="1"/><rect x="15" y="15" width="6" height="6" rx="1"/><path d="M9 6h9v9M6 9v9h9"/>',
    "language": '<path d="M3 5h12M9 3v2M6 5c0 7 8 10 8 10M12 5c0 7-8 10-8 10m11 6 4-11 4 11m-6-4h4"/>',
}


def t(en, ar):
    return ar if LANG == "ar" else en


def bi(en, ar, tag="span", attrs=""):
    return f'<{tag}{(" " + attrs) if attrs else ""}>{escape(t(en, ar))}</{tag}>'


def p(en, ar, cls=""):
    return bi(en, ar, "p", f'class="{cls}"' if cls else "")


def h(en, ar, level=2):
    return bi(en, ar, f"h{level}")


# The family site keeps the diagonal arrow pointing up-right in both languages.
# Inline SVG keeps the full-card hit area separate from the decorative arrow.
UP_RIGHT = ('<svg class="up-right" viewBox="0 0 20 20" fill="none" stroke="currentColor" '
            'stroke-width="2" stroke-linecap="round" stroke-linejoin="round" '
            'aria-hidden="true" focusable="false"><path d="M4 16L16 4M5 4h11v11"/></svg>')


NEXT = ('<svg class="next" width="18" height="18" viewBox="0 0 24 24" fill="none" '
        'stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" '
        'aria-hidden="true"><path d="M3 12h18m-8-8 8 8-8 8"/></svg>')


def icon(name):
    return '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + ICONS[name] + '</svg>'


def write(path, content):
    target = ROOT / path
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(content, encoding="utf-8")


def json_file(path):
    return json.loads((ROOT / path).read_text(encoding="utf-8"))


@lru_cache(maxsize=1)
def release_details():
    # Only a validated record can populate release claims, versioned links and indexing.
    record = json_file("assets/release.json")
    if release_errors(ROOT):
        return None
    version = record["applicationRelease"]["version"].removeprefix("v")
    evaluation = json_file(record["acceptanceReport"]["path"])["evaluation"]
    return version, evaluation, record["supportedInstallations"]


def release_links(hero=False):
    details = release_details()
    if not details:
        return ""
    version, _, _ = details
    base = "https://github.com/GhaylStack/ghayl-ai/releases"
    download = f"{base}/download/v{version}/"
    if hero:
        return (f'<a href="{download}ghayl-ai-{version}.tar.gz">'
                '<svg aria-hidden="true" viewBox="0 0 24 24"><path d="M12 3v13m-5-5 5 5 5-5M4 16v4h16v-4"/></svg>'
                f'{t("Download source","تنزيل المصدر")} <bdi>v{version}</bdi></a>')
    return (f'<div class="actions"><a class="btn btn-primary" href="{download}ghayl-ai-{version}.tar.gz">'
            f'{t("Download", "تنزيل")} <bdi>v{version}</bdi></a>'
            f'<a class="btn" href="{download}SHA256SUMS">SHA256SUMS</a>'
            f'<a class="btn" href="{base}/tag/v{version}">{t("Release notes","ملاحظات الإصدار")}</a></div>')


def measurement():
    details = release_details()
    if not details:
        return ("Last measured on bf3052e", "قياسات النسخة bf3052e"), (
            "The local 4B model completed 50/50 requests. Reviewers accepted 25/40 grounded answers and 9/10 abstentions. The target for grounded answers is 36/40.",
            "أكمل النموذج المحلي 4B الطلبات الخمسين. قبل المراجعون 25/40 إجابة موثقة و9/10 امتناعات. الحد المطلوب للإجابات الموثقة هو 36/40.")
    version, evaluation, _ = details
    completed = evaluation["completed"]
    grounded = evaluation["factualStrict"]["passed"]
    abstained = evaluation["abstention"]["passed"]
    return (f"v{version}", f"v{version}"), (
        f"The application completed {completed}/50 requests. Reviewers accepted {grounded}/40 grounded answers and {abstained}/10 abstentions.",
        f"أكمل التطبيق {completed}/50 طلبًا. قبل المراجعون {grounded}/40 إجابة موثقة و{abstained}/10 امتناعات.")


def header(prefix, other, homepage=False):
    other_lang = "en" if LANG == "ar" else "ar"
    sections = [
        ("tour", "Tour", "الجولة"), ("chooseTask", "Tasks", "المهام"), ("features", "Features", "الميزات"),
        ("architecture", "Architecture", "المعمارية"), ("technology", "Tech", "التقنيات"),
    ]
    if not release_details():
        sections = sections[2:]
    elif homepage:
        sections.append(("status", "Setup", "التشغيل"))
    links = ''.join(f'<a href="{prefix}{LANG}/#{key}">{t(en,ar)}</a>' for key,en,ar in sections)
    return f'''<a class="skip" href="#main">{t("Skip to content","الانتقال إلى المحتوى")}</a>
<header class="site-header"><div class="wrap header-inner">
<a class="brand" href="{prefix}{LANG}/"><img src="{prefix}assets/ghayl-ai.svg" width="34" height="38" alt=""/><bdi dir="ltr">Ghayl AI</bdi></a>
<nav class="site-nav" id="site-nav" aria-label="{t('Primary navigation','التنقل الرئيسي')}">{links}<a href="{prefix}docs/{LANG}/">{t("Docs","التوثيق")}</a></nav>
<div class="header-controls">
<a class="control" data-language-link href="{other}" lang="{other_lang}" hreflang="{other_lang}" aria-label="{t('Read this page in Arabic','اقرأ هذه الصفحة بالإنجليزية')}">{t('العربية','English')}</a>
<a class="control" data-search-link href="{prefix}docs/{LANG}/#search" aria-keyshortcuts="Control+k Meta+k" aria-label="{t('Search documentation','البحث في التوثيق')}">{icon("search")}<kbd>Ctrl K</kbd></a>
<button id="theme" type="button" class="control" data-theme-toggle aria-label="{t('Switch to dark theme','التبديل إلى السمة الداكنة')}" hidden><svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path class="moon" d="M20.8 13.2A9 9 0 0 1 10.8 3.2a9 9 0 1 0 10 10Z"/><g class="sun"><circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M2 12h2M20 12h2M4.93 4.93l1.42 1.42M17.65 17.65l1.42 1.42M4.93 19.07l1.42-1.42M17.65 6.35l1.42-1.42"/></g></svg></button>
<a class="git" href="https://github.com/GhaylStack/ghayl-ai"><img src="{prefix}assets/tech/github.png" alt="GitHub" width="22" height="22"/></a></div>
</div></header>'''


def footer(prefix):
    return f'''<footer class="footer"><div class="wrap footer-row"><a class="brand" href="{prefix}{LANG}/"><img src="{prefix}assets/ghayl-ai.svg" width="27" height="29" alt=""/><bdi dir="ltr">Ghayl AI</bdi></a>
{bi("Your knowledge, with sources.", "معرفتك، موثّقة بمصادرها.")}<div class="footer-links"><a href="{prefix}{LANG}/demo/">{t("Interactive demo","التجربة التفاعلية")}</a><a href="{prefix}{LANG}/start/">{t("Setup","التشغيل")}</a><a href="{prefix}docs/{LANG}/security/">{bi("Access boundaries", "حدود الوصول")}</a><a href="{prefix}docs/{LANG}/validation/">{bi("Validation notes", "ملاحظات التحقق")}</a><a href="{prefix}assets/release.json">{bi("Release record", "سجل الإصدار")}</a><a href="{prefix}assets/credits.txt">{bi("Image credits","مصادر الصور")}</a><a href="{prefix}assets/fonts/OFL.txt">{bi("Font license", "ترخيص الخط")}</a></div></div></footer>'''


def search_box(prefix, modal=False):
    docs = f"{prefix}docs/{LANG}/"
    content = f'''<h2 id="search-title">{t("Search documentation","ابحث في التوثيق")}</h2>
<form class="docs-search" role="search" action="{docs}" method="get" data-search-index="{prefix}docs/search-{LANG}.json">
<div class="search-row"><input id="search-query" name="q" type="search" maxlength="160" autocomplete="off" aria-label="{t('Search words','كلمات البحث')}" placeholder="{t('Try permissions, OCR or Qwen','جرّب صلاحيات أو تفريغ أو Qwen')}"/>
<button class="btn" type="submit">{t('Search','ابحث')}</button></div></form>
<p class="search-status" role="status" aria-live="polite"></p><ul class="search-results"></ul>'''
    if modal:
        return f'''<dialog id="search-dialog" aria-labelledby="search-title">
<button type="button" data-close class="control" aria-label="{t('Close','إغلاق')}">×</button>
{content}<a href="{docs}">{t("Browse all topics","جميع الموضوعات")}</a></dialog>'''
    return content + f'<noscript>{t("Search needs JavaScript. All topics are listed below.","يحتاج البحث إلى JavaScript. تصفّح الموضوعات أدناه.")}</noscript>'


@lru_cache(maxsize=2)
def asset_version(filename):
    # Match the repository's LF content when Git checks out text as CRLF.
    content = (ROOT / "assets" / filename).read_bytes().replace(b"\r\n", b"\n")
    return sha256(content).hexdigest()[:10]


def layout(title, content, prefix, other, description="", redirect=None):
    other_lang = "en" if LANG == "ar" else "ar"
    search = "" if 'id="search-query"' in content else search_box(prefix, modal=True)
    robots = "index,follow" if release_details() else "noindex,nofollow"
    redirect_data = ""
    if redirect:
        redirect_data = f' data-redirect-ar="{escape(redirect["ar"],quote=True)}" data-redirect-en="{escape(redirect["en"],quote=True)}"'
    meta = ""
    homepage = 'class="hero"' in content
    body = '<body data-page="home">' if homepage else '<body>'
    if homepage:
        url = f"https://ghaylstack.github.io/ghayl-ai/{LANG}/"
        summary = t("Search your own documents in Arabic and English and inspect each citation.",
                    "ابحث في مستنداتك بالعربية والإنجليزية وراجع مصدر كل إجابة.")
        meta = (f'<link rel="stylesheet" href="{prefix}assets/proof.css?v={asset_version("proof.css")}"/>'
                f'<script defer src="{prefix}assets/transcript.js?v={asset_version("transcript.js")}"></script>'
                f'<link rel="canonical" href="{url}"/><meta property="og:url" content="{url}"/>'
                f'<meta property="og:title" content="Ghayl AI · {escape(title)}"/>'
                f'<meta property="og:description" content="{summary}"/>'
                '<meta property="og:type" content="website"/>'
                '<meta property="og:image" content="https://ghaylstack.github.io/ghayl-ai/assets/wadi-800.webp"/>')
    return f'''<!doctype html>
<html lang="{LANG}" dir="{t('ltr','rtl')}"{redirect_data}><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/><meta name="color-scheme" content="light dark"/><meta name="robots" content="{robots}"/><meta name="description" content="{escape(description or t('Search your documents in Arabic and English and inspect the cited sources.','ابحث في مستنداتك بالعربية والإنجليزية وراجع المصادر التي تستند إليها الإجابات.'),quote=True)}"/><title>{escape(title)} · Ghayl AI</title>{meta}<link rel="alternate" hreflang="{other_lang}" href="{other}"/><link rel="icon" href="{prefix}assets/ghayl-ai.svg" type="image/svg+xml"/><link rel="stylesheet" href="{prefix}assets/site.css?v={asset_version("site.css")}"/><script>try{{document.documentElement.dataset.theme=localStorage.getItem('theme')||localStorage.getItem('ghayl.site.theme')||(matchMedia('(prefers-color-scheme: dark)').matches?'dark':'light')}}catch{{}}</script><script defer src="{prefix}assets/site.js?v={asset_version("site.js")}"></script></head>{body}{header(prefix,other,homepage)}{content}{footer(prefix)}{search}</body></html>'''


def render_blocks(blocks):
    rendered, toc = [], []
    section = 0
    for block in blocks:
        kind = block["type"]
        text = escape(block.get("text", ""))
        if kind == "heading":
            section += 1
            ident = f"section-{section}"
            rendered.append(f'<h2 id="{ident}">{text}</h2>')
            toc.append((ident, block["text"]))
        elif kind == "paragraph":
            rendered.append(f'<p class="{"lead" if block.get("lead") else ""}">{text}</p>')
        elif kind == "callout":
            rendered.append(f'<div class="callout"><p>{text}</p></div>')
        elif kind == "code":
            rendered.append(f'<div class="code-block"><pre dir="ltr"><code>{text}</code></pre><button type="button" class="copy-code" hidden>{t("Copy code","نسخ الأمر")}</button></div>')
        elif kind == "list":
            rendered.append('<ul>' + ''.join(f'<li>{escape(item)}</li>' for item in block["items"]) + '</ul>')
        elif kind == "table":
            heads = ''.join(f'<th scope="col">{escape(item)}</th>' for item in block["headers"])
            rows = ''.join('<tr>' + ''.join(f'<td>{escape(item)}</td>' for item in row) + '</tr>' for row in block["rows"])
            rendered.append(f'<div class="table-wrap"><table class="release-table"><thead><tr>{heads}</tr></thead><tbody>{rows}</tbody></table></div>')
        elif kind == "links":
            rendered.append('<p>' + ' · '.join(f'<a href="{escape(item["url"],quote=True)}">{escape(item["text"])}</a>' for item in block["items"]) + '</p>')
        else:
            raise ValueError(f"Unknown public content block: {kind}")
    return ''.join(rendered), toc


def plain_text(page):
    parts = [page["title"], page["description"]]
    for block in page["blocks"]:
        parts.append(block.get("text", ""))
        parts.extend(item if isinstance(item, str) else item["text"] for item in block.get("items", []))
        parts.extend(block.get("headers", []))
        parts.extend(cell for row in block.get("rows", []) for cell in row)
    return re.sub(r"\s+", " ", " ".join(parts)).strip()


def source_note(slug, prefix):
    source = json_file("content/source-map.json")
    paths = source["references"][slug]
    source_base = source.get("publicPinnedBase") if source.get("visibility") == "public" else None
    lines = ''.join('<li>' + (f'<a href="{escape(source_base+path,quote=True)}"><code dir="ltr">{escape(path)}</code></a>' if source_base else f'<code dir="ltr">{escape(path)}</code>') + '</li>' for path in paths)
    return f'''<details class="source-note"><summary>{t('Source and evidence references','مراجع المصدر والدليل')}</summary>{p("These files describe the reviewed application revision. Each measurement applies to the specific configuration and revision tested.", "توضح هذه الملفات سلوك النسخة التي خضعت للمراجعة. تخص كل نتيجة الإعداد والنسخة اللذين اختُبرا.")}<p><code dir="ltr">{escape(source['reviewedCommit'])}</code></p><ul>{lines}</ul><p><a href="{prefix}content/source-map.json">{t('Reviewed source map','خريطة المصدر المراجع')}</a> · <a href="{prefix}assets/release.json">{t('Release and acceptance record','سجل الإصدار والقبول')}</a></p></details>'''


def release_evidence(prefix):
    record = json_file("assets/release.json")
    links = f'<p><a href="{prefix}assets/release.json">{t("Machine-readable release record","سجل إصدار قابل للقراءة آليًا")}</a></p>'
    acceptance = record.get("acceptanceReport")
    if release_details():
        links += f'<p><a href="{prefix}{escape(acceptance["path"],quote=True)}">{t("Release acceptance summary","ملخص قبول الإصدار")}</a></p>'
    checkpoint, result = measurement()
    return '<section id="release-evidence">' + h("Release evidence", "دليل الإصدار") + h(*checkpoint, 3) + p(*result) + links + '</section>'


DOC_GROUPS = [
    ("Start here", "ابدأ هنا", ("quickstart", "knowledge")),
    ("Work with documents", "العمل على المستندات", ("processing", "automation")),
    ("Operate and verify", "التشغيل والتحقق", ("security", "models", "validation")),
]


def handbook_nav(current=None):
    root = "../" if current else "./"
    topics = {name: t(en, ar) for name, en, ar in PAGES}
    label = t("Browse documentation", "تصفّح التوثيق")
    active = ' aria-current="page"'
    groups = []
    for en, ar, names in DOC_GROUPS:
        links = "".join(
            f'<a href="{root}{name}/"{active if current == name else ""}>{escape(topics[name])}</a>'
            for name in names
        )
        groups.append(f'<details open><summary>{t(en,ar)}</summary><div>{links}</div></details>')
    return f'''<nav class="handbook-nav" aria-label="{label}">
<details open data-handbook-menu><summary>{label}</summary>
<a class="handbook-home" href="{root}"{active if not current else ""}>{t("All topics and search","جميع الموضوعات والبحث")}</a>
{"".join(groups)}</details></nav>'''


def breadcrumbs(prefix, title=None):
    guide = t("Documentation", "التوثيق")
    version = release_details()
    badge = f'<bdi class="guide-version">v{version[0]}</bdi>' if version else ""
    trail = f'<a href="../">{guide}</a> / <span aria-current="page">{escape(title)}</span>' if title else f'<span aria-current="page">{guide}</span>'
    return (f'<nav class="guide-trail" aria-label="{t("Breadcrumbs","مسار التنقّل")}">'
            f'<a href="{prefix}{LANG}/"><bdi>Ghayl AI</bdi></a> / {trail}{badge}</nav>')


def document(slug, page):
    prefix = "../../../"
    body, toc = render_blocks(page["blocks"])
    if slug == "validation":
        body += release_evidence(prefix)
        toc.append(("release-evidence", t("Release evidence","دليل الإصدار")))
    label = t("On this page", "في هذه الصفحة")
    anchors = "".join(f'<li><a href="#{ident}">{escape(text)}</a></li>' for ident, text in toc)
    outline = (f'<nav class="page-toc" aria-label="{label}"><details open data-handbook-outline>'
               f'<summary>{label}</summary><ul>{anchors}</ul></details></nav>')
    index = next(i for i, item in enumerate(PAGES) if item[0] == slug)
    neighbours = []
    for target, rel, text in [(index-1, "prev", t("Previous","السابق")), (index+1, "next", t("Next","التالي"))]:
        if 0 <= target < len(PAGES):
            name, en, ar = PAGES[target]
            neighbours.append(f'<a href="../{name}/" rel="{rel}"><span>{text}</span><strong>{escape(t(en,ar))}</strong></a>')
    downloads = release_links() if slug == "quickstart" else ""
    content = f'''<main id="main" class="wrap docs-layout handbook">
{handbook_nav(slug)}{outline}
<article class="doc-content">{breadcrumbs(prefix,page["title"])}
<h1>{escape(page["title"])}</h1>{downloads}{body}{source_note(slug,prefix)}
<nav class="doc-next" aria-label="{t("Reading order","ترتيب القراءة")}">{"".join(neighbours)}</nav>
</article></main>'''
    other = f'../../{"en" if LANG=="ar" else "ar"}/{slug}/'
    return layout(page["title"], content, prefix, other, page["description"])


def docs_index(pages):
    title = t("Ghayl AI handbook", "دليل غيل AI")
    lead = p("Run Ghayl AI, check your first citation or configure a local model.",
             "شغّل غيل AI، أو راجع أول استشهاد، أو اضبط نموذجًا محليًا.", "lead")
    cards = ""
    for en, ar, slugs in DOC_GROUPS:
        cards += h(en, ar) + '<div class="topic-grid">'
        for slug in slugs:
            page = pages[slug]
            cards += f'<article class="card"><h3><a href="{slug}/">{escape(page["title"])}<span class="arr" aria-hidden="true">{NEXT}</span></a></h3><p>{escape(page["description"])}</p></article>'
        cards += '</div>'
    content = f'''<main id="main" class="wrap docs-layout handbook handbook-index">
{handbook_nav()}<div class="docs-index">{breadcrumbs("../../")}
<h1>{title}</h1>{lead}
<div class="actions"><a class="btn btn-primary" href="quickstart/">{t("Run locally","شغّل محليًا")}{NEXT}</a>
<a class="btn" href="knowledge/#section-7">{t("Check your first citation","راجع أول استشهاد")}</a></div>
<section id="search" class="search-panel">{search_box("../../")}</section>
<section class="topics" aria-label="{t("All topics","جميع الموضوعات")}">{cards}</section></div></main>'''
    return layout(title, content, "../../", f'../{"en" if LANG=="ar" else "ar"}/')




def entry(ar,en,prefix,title_en="Choose your language",title_ar="اختر لغتك"):
    content='<main id="main" class="wrap entry-page"><h1>'+escape(title_ar)+'</h1><p lang="en" dir="ltr">'+escape(title_en)+'</p><div class="actions"><a class="btn btn-primary" lang="ar" href="'+ar+'">العربية</a><a class="btn" lang="en" href="'+en+'">English</a></div><p>'+t("Both pages work without JavaScript.","تعمل الصفحتان دون JavaScript.")+'</p></main>'
    return layout(title_ar,content,prefix,en,redirect={"ar":ar,"en":en})


def not_found():
    base=json_file("assets/release.json")["projectBase"]
    content=f'<main id="main" class="wrap entry-page"><div class="eyebrow">404</div><h1>تعذر العثور على الصفحة</h1><p>قد يكون العنوان تغير. اختر صفحة المنتج أو ابحث في التوثيق.</p><h2 lang="en" dir="ltr">Page not found</h2><p lang="en" dir="ltr">The address may have changed. Open the product or search the documentation.</p><div class="actions"><a class="btn" href="{base}ar/">الرئيسية العربية</a><a class="btn" lang="en" href="{base}en/">English home</a><a class="btn" href="{base}docs/ar/#search">البحث</a><a class="btn" lang="en" href="{base}docs/en/#search">Search</a></div></main>'
    return layout("الصفحة غير موجودة / Page not found",content,base,base+"en/")


def main():
    global LANG
    for lang in ("ar","en"):
        LANG=lang
        pages={slug:json_file(f"content/{lang}/{slug}.json")for slug,_,_ in PAGES}
        for slug,page in pages.items():write(f"docs/{lang}/{slug}/index.html",document(slug,page))
        write(f"docs/{lang}/index.html",docs_index(pages))
        write(f"docs/search-{lang}.json",json.dumps([{"id":slug,"title":page["title"],"description":page["description"],"text":plain_text(page),"url":f"{slug}/"}for slug,page in pages.items()],ensure_ascii=False,indent=2)+"\n")
        homepage=home(pages)
        write(f"{lang}/index.html",layout(t("Ask your documents and check the source","اسأل مستنداتك وراجع المصدر"),homepage,"../",f'../{"en"if lang=="ar"else"ar"}/'))
        render_experiences(lang, t, layout, write, release_details(), NEXT)
    LANG="ar"
    write("index.html",entry("ar/","en/",""))
    write("docs/index.html",entry("ar/","en/","../","Choose documentation language","اختر لغة التوثيق"))
    for slug,en,ar in PAGES:write(f"docs/{slug}.html",entry(f"ar/{slug}/",f"en/{slug}/","../",en,ar))
    write("404.html",not_found())
    write(".nojekyll","")
    print(f"Generated {len(PAGES)} topics in two independent languages, search indexes, and recovery/legacy entries.")


# The homepage has its own compact product composition below; article content is in content/{ar,en}.

def guide(topic, section=None):
    return f"../docs/{LANG}/{topic}/" + (f"#section-{section}" if section else "")


def heading(index, label, title, intro, control=""):
    return (f'<div class="section-heading"><div class="eyebrow"><bdi>{index:02}</bdi> / {t(*label)}</div>'
            f'{h(*title)}{control}{p(*intro)}</div>')


def metrics():
    details = release_details()
    if not details:
        return ""
    version, evaluation, _ = details
    counts = [
        ("retrieval", "Required passages in top five", "الدليل ضمن أول خمس نتائج"),
        ("factualStrict", "Complete, supported answers", "إجابات مكتملة وموثّقة"),
        ("abstention", "Correct refusals", "امتناع صحيح عند غياب الدليل"),
    ]
    figures = "".join(
        f'<div><strong dir="ltr">{evaluation[key]["passed"]}/{evaluation[key]["total"]}</strong>{t(en, ar)}</div>'
        for key, en, ar in counts
    )
    return f'''<section class="wrap metrics" id="results">
<div><h2>{t("Local API evaluation","تقييم محلي للإصدار")} <bdi>v{version}</bdi></h2>
<a href="{guide('validation')}">{evaluation["completed"]} {t("fixed test questions","سؤالًا تجريبيًا ثابتًا")} {NEXT}</a></div>{figures}</section>'''


PLAY = ('<svg class="play-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" '
        'stroke="currentColor" stroke-width="1.8" aria-hidden="true"><circle cx="12" cy="12" r="9"/>'
        '<path d="M10 8.5v7l5-3.5z" fill="currentColor" stroke="none"/></svg>')


def getting_started():
    if not release_details():
        return ""
    tasks = [
        ("text", "Text document", "مستند نصي", "knowledge", 3,
         "Extract deadlines", "استخراج المواعيد",
         "Select a document and ask the assistant to extract the fields you need.",
         "اختر مستندًا وحدّد للمساعد الحقول التي تريد استخراجها.",
         "List the deadlines and the person responsible for each task. Flag any missing names.",
         "اذكر موعد كل مهمة والمسؤول عنها، وبيّن أي مهمة لم يُذكر اسم المسؤول عنها."),
        ("scan", "Scanned page", "صفحة ممسوحة", "processing", 1,
         "Read a printed form", "قراءة نموذج مطبوع",
         "Set up local OCR. Import the page and check the recognized text against the original before asking.",
         "جهّز التعرّف الضوئي محليًا. أضف الصفحة وطابق النص المستخرج مع الأصل قبل طرح السؤال.",
         "Which documents does this form ask the applicant to attach?",
         "ما المستندات التي يطلب النموذج من مقدّم الطلب إرفاقها؟"),
        ("recording", "Recording", "تسجيل صوتي", "processing", 2,
         "Review meeting decisions", "مراجعة قرارات الاجتماع",
         "Transcribe the recording locally, save the transcript and verify names and dates against the audio.",
         "فرّغ التسجيل محليًا، واحفظ النص ثم طابق الأسماء والتواريخ مع الصوت.",
         "Summarize the decisions and separate them from proposals still under discussion.",
         "لخّص القرارات وافصلها عن المقترحات التي ما زالت قيد النقاش."),
    ]
    controls, panels = [], []
    for key, en, ar, slug, section, title_en, title_ar, body_en, body_ar, sample_en, sample_ar in tasks:
        controls.append(f'<label><input type="radio" name="material" value="{key}" aria-controls="plan-{key}"'
                        f'{" checked" if key == "text" else ""}/>{t(en,ar)}</label>')
        panels.append(f'''<article id="plan-{key}">
<div class="plan-bar"><i aria-hidden="true"></i>{t(title_en,title_ar)}</div>
<p>{t(body_en,body_ar)}</p>
<blockquote>{t(sample_en,sample_ar)}</blockquote>
<a href="{guide(slug,section)}">{t("Read the steps","اقرأ الخطوات")} {NEXT}</a></article>''')
    return f'''<section class="section wrap" id="try">
<small><bdi>GHAYL AI</bdi> / {t("GET STARTED","البداية")}</small>
<h2>{t("From a question to the source.","من السؤال إلى مصدر الإجابة.")}</h2>
<div class="try-grid">
<article><small>{t("INTERACTIVE DEMO","تجربة تفاعلية")}</small>
<h3>{t("Ask about a policy.","اسأل عن سياسة حفظ السجلات.")}</h3>
<p>{t("Find out how long to keep a file. Open the citation, check when the period starts, then try a question the policy doesn’t answer.",
      "اعرف كم تحتفظ بالملف، وافتح الاستشهاد لتتأكّد من تاريخ بدء المدة. ثم جرّب سؤالًا لا تجيب عنه السياسة.")}</p>
<a class="btn btn-primary" href="demo/">{t("Try the demo","جرّب غيل AI")}{NEXT}</a>
<p class="try-note">{t("A browser simulation with sample data. No account or upload required.",
                        "محاكاة في المتصفح ببيانات تجريبية، دون تسجيل أو رفع ملفات.")}</p></article>
<article><small>{t("LOCAL SETUP","التشغيل المحلي")}</small>
<a class="try-preview" href="start/"><img loading="lazy" width="1280" height="800" src="../assets/tour/ask-{LANG}-light.png" data-ask-preview alt="{t("Setup walkthrough with a simulated answer","شرح التشغيل مع إجابة تجريبية")}"/><span>{PLAY}</span></a>
<h3>{t("Run it on your server.","شغّله على خادمك.")}</h3>
<p>{t("Check the requirements, copy the commands and verify your first local answer.",
      "راجع المتطلبات، وانسخ الأوامر، ثم تحقّق من أول إجابة على خادمك.")}</p>
<a class="btn" href="start/">{t("Step-by-step setup","شرح التشغيل خطوة بخطوة")}{NEXT}</a></article>
</div></section>
<section class="section wrap" id="chooseTask">
<small><bdi>GHAYL AI</bdi> / {t("WORKSPACE","مساحة العمل")}</small>
<h2>{t("What are you working with?","ما نوع المصدر الذي تعمل عليه؟")}</h2>
<div class="task-grid"><div>
<p>{t("Choose a source for a sample question you can use in your local workspace.",
      "اختر نوع المصدر لتجد مثالًا لسؤال يمكنك طرحه في مساحة عملك المحلية.")}</p>
<fieldset hidden><legend>{t("Source type","نوع المصدر")}</legend>{''.join(controls)}</fieldset>
<a href="{guide('models',4)}">{t("Check service availability","تحقّق من جاهزية الخدمات")} {NEXT}</a></div>
<div class="plans" aria-live="polite">{''.join(panels)}</div></div>
</section>'''


def tour():
    if not release_details():
        return ""
    labels = [
        ("ask", "Ask Ghayl", "اسأل غيل"),
        ("example", "Citation", "الاستشهاد"),
        ("workflow", "Workflow history", "سجل المسارات"),
        ("audio", "Recordings", "التسجيلات"),
    ]
    choices = ''.join(f'<button type="button" aria-controls="scene-{key}" aria-pressed="{str(key=="ask").lower()}">{t(en,ar)}</button>'
                      for key, en, ar in labels)
    ask = f"../assets/tour/ask-{LANG}-light.png"
    preview = f'''<figure class="scene capture ask-capture" id="scene-ask">
<a class="frame" href="{ask}">{currents()}<img data-ask-preview loading="lazy" src="{ask}" width="1280" height="800" alt="{t("Ask Ghayl cites a records policy","واجهة اسأل غيل تعرض إجابة مع مصدرها")}"/>
<span>{t("Enlarge screenshot","تكبير اللقطة")}{UP_RIGHT}</span></a>
<figcaption><small>{t("Simulated answer · Sample data","محاكاة لإجابة · بيانات تجريبية")}</small>
{h("Ask a question in your language","اطرح سؤالك بلغتك",3)}
{p("The answer points to the policy version it used. Compare it with the original wording before you act.",
   "تُظهر الإجابة إصدار السياسة الذي استندت إليه. راجع النص الأصلي قبل اتخاذ قرارك.")}
<a class="btn" href="demo/#retention">{t("Try this question","جرّب هذا السؤال")}{NEXT}</a></figcaption></figure>'''
    gallery = ""
    for key, title, copy, target in [
        ("workflow", ("Inspect a run", "راجع نتيجة المسار"),
         ("Open the retrieved source from a saved run. If its version or your access changes, the affected result is hidden.",
          "افتح المصدر من سجل تشغيل المسار. إذا تغيّر الإصدار أو سُحبت صلاحيتك، يحجب النظام النتيجة التي اعتمدت على هذا المصدر."),
         guide("automation", 2)),
        ("audio", ("Prepare a recording", "جهّز تسجيلًا"),
         ("Save the transcript and segment times in your library. Keep the original audio to check names and numbers.",
          "احفظ التفريغ وتوقيت المقاطع في المكتبة. احتفظ بالتسجيل الأصلي لمراجعة الأسماء والأرقام."),
         guide("processing", 2)),
    ]:
        path = f"../assets/tour/{key}-{LANG}-light.png"
        w, height = (390, 844) if LANG == "ar" else (1440, 1000)
        gallery += f'''<figure class="scene capture" id="scene-{key}">
<a class="frame" href="{path}">{currents()}<img loading="lazy" src="{path}" width="{w}" height="{height}" alt="{t(*title)}"/>
<span>{t("Enlarge screenshot","تكبير اللقطة")}{UP_RIGHT}</span></a>
<figcaption><small>{t("Web dashboard · Sample data","لوحة الويب · بيانات تجريبية")}</small>
{h(*title,3)}{p(*copy)}<a href="{target}">{t("Read the guide","اقرأ الدليل")}{NEXT}</a></figcaption></figure>'''
    title = heading(1, ("PRODUCT TOUR", "جولة في المنتج"),
                    ("Follow an answer to its source.", "تتبّع الإجابة إلى مصدرها."),
                    ("Open a sample citation or explore workflow history and recordings from the web workspace.",
                     "ابدأ بسياسة تجريبية، ثم استكشف شاشتين من تطبيق الويب."))
    return f'''<section class="wrap section" id="tour">{title}
<div class="choices" data-switcher role="group" aria-label="{t("Choose a view","اختر العرض")}" hidden>{choices}</div>
{preview}
<div class="scene case" id="scene-example">
<div class="case-question">
<small>{t("Illustrative example · Fictional policy","مثال توضيحي · سياسة افتراضية")}</small>
{h("How long do we keep records?", "كم نحتفظ بالسجلات؟",3)}
<div class="answer"><img src="../assets/ghayl-ai.svg" alt="" width="30" height="32"/>
<div><strong dir="ltr">Ghayl AI</strong>{p("Seven years from the date the file closes.", "سبع سنوات من تاريخ إغلاق الملف.")}</div></div>
<a href="#citation">{t("Inspect citation [1]","راجع الاستشهاد [1]")}{NEXT}</a>
</div>
<div class="clause" id="citation" tabindex="-1">
<div class="clause-top">{icon("source")} <b>{t("Records policy","سياسة حفظ السجلات")}</b><bdi>{t("Version 1","الإصدار 1")}</bdi></div>
<blockquote>{t("Keep records for seven years","تُحفظ السجلات سبع سنوات")} <mark>{t("from the date the file closes.","من تاريخ إغلاق الملف.")}</mark></blockquote>
<details><summary>{t("Who approves disposal?","من يعتمد إتلاف السجلات؟")}</summary>
{p("The policy names no approver. With only this source, the assistant should decline to name one.",
   "لم تسمِّ السياسة من يعتمد الإتلاف. إذا كانت المصدر الوحيد، فالمتوقع أن يمتنع المساعد عن تحديد شخص.")}</details>
<a href="{guide('knowledge',7)}">{t("Reproduce this example locally","طبّق المثال محليًا")}{NEXT}</a>
</div></div>{gallery}
<dialog id="enlarge" aria-label="{t("Screenshot","لقطة الشاشة")}"><form method="dialog"><button class="control" aria-label="{t("Close","إغلاق")}">×</button></form><div></div></dialog></section>'''


def directory():
    groups = [
        ("all", "All", "الكل"), ("library","Library","المكتبة"),
        ("assistant","Assistant","المساعد"), ("operations","Workflows & media","المسارات والوسائط"),
    ]
    cards = [
        ("library","library","Collections","المجموعات",
         "Add text, Markdown, DOCX or PDF. Choose specific readers or share with your organization.",
         "أضف نصًا أو مستندات Markdown وDOCX وPDF. اختر قرّاء محدّدين أو شارك المجموعة مع المؤسسة.","knowledge",1),
        ("library","shield","Source approval","اعتماد المصادر",
         "An owner submits a version. A second authorized reader approves or rejects it. Edits need a new review.",
         "يقدّم المالك إصدارًا ويعتمده أو يرفضه مراجع آخر مخوّل. يحتاج الإصدار المعدّل إلى مراجعة جديدة.","knowledge",5),
        ("library","source","Versions and history","الإصدارات والسجل",
         "Reopen an answer and the server checks every source again. Losing access hides dependent answers.",
         "عند فتح إجابة قديمة يعيد الخادم فحص مصادرها. إذا فقدت صلاحية الوصول حُجبت الإجابة المرتبطة بها.","security",2),
        ("assistant","search","Three ways to search","ثلاث طرق للبحث",
         "Look for exact terms, related meanings or both. Word search also works without a model.",
         "ابحث بالكلمات أو بالمعنى أو اجمع بينهما. يمكنك البحث بالكلمات حتى عند توقّف النماذج.","knowledge",2),
        ("assistant","chat","Cited answers","إجابات بمصادرها",
         "Ask in Arabic or English. Open a passage and check the document version, page or section.",
         "اسأل بالعربية أو الإنجليزية، ثم افتح المقطع وراجع إصدار المستند والصفحة أو القسم.","knowledge",4),
        ("assistant","extract","Summaries and fields","التلخيص والاستخراج",
         "Select one document of up to 24,000 characters to summarize or extract fields such as dates.",
         "اختر مستندًا لا يتجاوز 24 ألف حرف لتلخيصه أو استخراج حقول منه مثل التواريخ.","knowledge",3),
        ("operations","workflow","Knowledge workflows","مسارات المعرفة",
         "Review and start up to eight steps manually. Choose what happens when a step finds no evidence.",
         "راجع ما يصل إلى ثماني خطوات ثم شغّلها يدويًا. حدّد المسار التالي عند غياب الدليل.","automation",1),
        ("operations","folder","Local folders","المجلدات المحلية",
         "Import and refresh files from an approved folder. External account connectors use simulated data only.",
         "استورد ملفات مجلد معتمد وحدّثها يدويًا. تعمل موصلات الحسابات الخارجية ببيانات محاكاة فقط.","automation",4),
        ("operations","audio","Scans and recordings","الصور والتسجيلات",
         "Read printed pages or transcribe an uploaded recording with local tools. Check the result against the original.",
         "اقرأ الصفحات المطبوعة أو فرّغ تسجيلًا مرفوعًا بأدوات محلية. راجع النتيجة مع الأصل.","processing",1),
    ]
    filters = ''.join(f'<button type="button" data-group="{key}" aria-pressed="{str(key=="all").lower()}">{t(en,ar)}</button>'
                      for key,en,ar in groups)
    category = {key: t(en,ar) for key,en,ar in groups}
    items = ""
    for i, (group,symbol,en,ar,de,da,doc,section) in enumerate(cards,1):
        items += f'''<article class="card" data-category="{group}">
<div class="card-icon">{icon(symbol)}</div><small><bdi>{i:02}</bdi> / {category[group]}</small>
<h3><a href="{guide(doc,section)}">{t(en,ar)}{UP_RIGHT}</a></h3>{p(de,da)}</article>'''
    title = heading(2, ("FEATURE DIRECTORY","دليل الميزات"), ("What can you do with Ghayl AI?", "ماذا يمكنك أن تفعل مع غيل AI؟"),
                    ("Choose a feature to see how to use it, from sharing a collection to checking a recording.", "اختر إحدى الميزات لقراءة خطوات استخدامها، من مشاركة مجموعة مع فريقك إلى مراجعة تفريغ تسجيل."))
    return f'''<section id="features" class="section"><div class="wrap">{title}
<div class="choices" role="group" data-filter aria-label="{t("Filter features","تصفية الميزات")}" hidden>{filters}</div>
<div class="cards">{items}</div></div></section>'''


def architecture():
    layers = [
        ("M2 3h20v14H2zM12 17v4m-5 0h10",
         "Web workspace", "مساحة العمل",
         "Select a collection and ask a complete question. For a summary or field extraction, choose one document.",
         "اختر مجموعة واطرح سؤالًا كاملًا. للتلخيص أو استخراج الحقول اختر مستندًا واحدًا.",
         ("React", "TypeScript", "Tajawal"), "knowledge", 3),
        ("M8 6l-6 6 6 6m8-12 6 6-6 6M14 3l-4 18",
         "ASP.NET Core 11 API", "واجهة التطبيق",
         "The API checks your organization and collection permissions. Only documents you can read enter the search.",
         "يتحقّق الخادم من مؤسستك وصلاحياتك في المجموعة. يقتصر البحث على المستندات التي يحق لك قراءتها.",
         ("ASP.NET Core 11", "KnowledgeAccess"), "security", 1),
        ("M3 6a9 4 0 1 0 18 0 9 4 0 1 0-18 0M3 6v12a9 4 0 0 0 18 0V6M3 12a9 4 0 0 0 18 0",
         "Document retrieval", "استرجاع المقاطع",
         "The application ranks current passages by words, meaning or both. Word search can run without the embedding model.",
         "يرتّب التطبيق مقاطع الإصدار الحالي بالكلمات أو بالمعنى أو بكليهما. يعمل البحث بالكلمات دون نموذج التضمين.",
         ("PostgreSQL", "EF Core", "Qwen3 Embedding"), "knowledge", 2),
        ("M12 2l10 5-10 5L2 7zM2 12l10 5 10-5M2 17l10 5 10-5",
         "Local answer and citations", "الإجابة المحلية والاستشهادات",
         "The local model drafts an answer. Before saving, the API verifies citation references and rechecks access and source versions. Review the cited passage yourself.",
         "يصوغ النموذج المحلي الإجابة، ثم يفحص الخادم مراجع الاستشهادات والصلاحيات وإصدارات المصادر قبل الحفظ. راجع النص المستشهد به بنفسك.",
         ("llama.cpp", "Qwen3.5-4B"), "security", 2),
    ]
    buttons, panels = [], []
    for i, (path, en, ar, de, da, tags, topic, section) in enumerate(layers, 1):
        buttons.append(f'''<button type="button" aria-controls="layer-{i}" aria-pressed="{str(i == 1).lower()}">
<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="{path}"/></svg>{t(en,ar)}</button>''')
        badges = ''.join(f'<bdi dir="ltr">{tag}</bdi>' for tag in tags)
        panels.append(f'''<article id="layer-{i}"><small>{t("LAYER","الطبقة")} <bdi dir="ltr">{i:02} / 04</bdi></small>
{h(en,ar,3)}{p(de,da)}<div class="branches">{badges}</div>
<a href="{guide(topic,section)}">{t("Read the guide","اقرأ الدليل")}{UP_RIGHT}</a></article>''')
    return f'''<section class="section wrap" id="architecture">
<div class="eyebrow"><bdi>03</bdi> / {t("ARCHITECTURE","المعمارية")}</div>
{h("Follow a question through Ghayl AI.", "تتبّع سؤالك داخل غيل AI.")}
<div class="arch">{currents()}<div class="flow" role="group" aria-label="{t("Choose a layer","اختر طبقة")}" hidden>{''.join(buttons)}</div>
<div class="layers" aria-live="polite">{''.join(panels)}</div></div></section>'''


# One timeline per technology, shared by the strip and the card. Timings and
# traces for common tools follow GhaylStack. The remaining marks describe AI tasks.
# Values are the motion name, duration and phase in seconds, and a 72px trace.
MARKS = {
    "Qwen": ("inference", 5.36, -1.28, "M15 9l5-4h8m16 62h8l5-4M6 31l-4 5 4 5m60-10 4 5-4 5"),
    "llama.cpp": ("mesh", 6.45, -3.44, "M8 26V16l10-6m36 52 10-6V46"),
    "Whisper": ("listen", 5.08, -2.18, "M7 27q-5 9 0 18m-4-22q-6 13 0 26m62-22q5 9 0 18m4-22q6 13 0 26"),
    ".NET": ("runtime", 4.3, 0, "M4 29v14m64-14v14M29 68h14"),
    "EF Core": ("query", 6.954, -1.66, "M23 64q13 6 26 0m-26 4q13 6 26 0"),
    "PostgreSQL": ("elephant", 4.462, -4.98, "M5 47q0 13 9 15m-12-9q2 9 8 12"),
    "Node.js": ("node", 7.521, -1.09, "M24 8 36 2l12 6m0 56-12 6-12-6"),
    "Tesseract": ("scan", 5.8, -0.67, "M5 23V7h16m30 58h16V49M3 36h8m50 0h8"),
    "Poppler": ("sheet", 6.194, -0.26, "M16 65h40m-40 4h40M28 64v6m16-6v6"),
    "FFmpeg": ("wave", 4.76, -2.55, "M2 33v6m4-12v18m60-18v18m4-12v6"),
    "React": ("orbit", 42, -1.47, "M6 30Q8 17 18 11M66 42Q64 55 54 61"),
    "TypeScript": ("type", 5.87, -2.3, "M61 46v15m-17 4h12"),
    "Vite": ("spark", 7.197, -3.13, "M52 4h6l-4 6h5l-7 8M9 56l-4 6"),
    "Tailwind CSS": ("breeze", 4.624, -3.96, "M2 42h8M56 21h12m-7 5h9"),
    "GitHub": ("octocat", 4.948, -1.92, ""),
}


def motion_attrs(name):
    flow, period, phase, _ = MARKS[name]
    return (f'data-flow="{flow}" style="--flow:gs-{flow};--period:{period}s;--phase:{phase}s"')


def trace(name):
    return ('<svg class="gs-trace" aria-hidden="true" focusable="false" viewBox="0 0 72 72" '
            'fill="none" stroke="currentColor" stroke-width="1.55" stroke-linecap="round" '
            f'stroke-linejoin="round"><path pathLength="1" d="{MARKS[name][3]}"/></svg>')


def technology():
    groups = [
        ("Local models", "النماذج المحلية", [0, 7, 1]),
        ("Runtime and data", "التشغيل والبيانات", [2, 11, 3, 6]),
        ("Document and audio tools", "أدوات المستندات والصوت", [8, 9, 10]),
        ("Web workspace", "واجهة الويب", [4, 5, 12, 13]),
    ]
    # Use functional glyphs for tools without a bundled logo.
    glyphs = {
        "llama.cpp": "M6 6l6-3 6 3 3 6-3 6-6 3-6-3-3-6zM6 6l12 12M6 18 18 6M3 12h18",
        "Tesseract": "M3 8V3h5m8 0h5v5m0 8v5h-5M8 21H3v-5M8 16l4-9 4 9m-6-3h4",
        "Poppler": "M5 3h9l5 5v13H5zM14 3v5h5M8 12h8m-8 4h5",
        "FFmpeg": "M3 10v4m4-8v12m5-15v18m5-14v10m4-7v4",
    }
    tiles = []
    for n, (en, ar, indices) in enumerate(groups, 1):
        marks = []
        for j, i in enumerate(indices):
            name, file, de, da, topic = TOOLS[i]
            if file:
                mark = f'<img loading="lazy" decoding="async" src="../assets/tech/{file}" width="46" height="46" alt=""/>'
            else:
                mark = (f'<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" '
                        f'stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="{glyphs[name]}"/></svg>')
            marks.append(f'''<details class="tool" id="tech-{i}" name="tools-{n}"{" open" if j == 0 else ""}>
<summary {motion_attrs(name)}><span class="badge">{mark}{trace(name)}</span><bdi dir="ltr">{name}</bdi></summary>
<div class="info">{p(de,da)}<a href="{guide(topic)}">{t("Related guide","الدليل المرتبط")}{UP_RIGHT}</a></div></details>''')
        tiles.append(f'''<article class="tile"><div class="tile-head">{h(en,ar,3)}<span dir="ltr">{n:02}</span></div>
<div class="marks">{''.join(marks)}</div><div class="role" aria-live="polite"></div></article>''')
    motion = (f'<button type="button" data-tech-motion hidden data-pause="{t("Pause motion","إيقاف الحركة")}" '
              f'data-reduced="{t("Reduced motion follows your device","الحركة مخفّضة حسب إعداد جهازك")}" '
              f'data-play="{t("Resume motion","استئناف الحركة")}">{t("Pause motion","إيقاف الحركة")}</button>')
    title = heading(4, ("GHAYL AI","غيل AI"), ("Technology ecosystem", "منظومة التقنيات"),
                    ("Explore the 14 components behind Ghayl AI. Select a component to see its role and open its guide.",
                     "استكشف 14 مكوّنًا في غيل AI. اختر مكوّنًا لمعرفة دوره وفتح الدليل المرتبط به."), motion)
    return f'<section id="technology" class="section wrap">{title}<div class="bento">{"".join(tiles)}</div></section>'


# Only the technologies used by this product are listed. A missing mark uses a text label.
TOOLS = [
    ("Qwen","qwen-color.svg","Qwen3.5-4B generates answers. Qwen3 Embedding 0.6B powers semantic retrieval.","يولّد Qwen3.5-4B الإجابات ويخدم Qwen3 Embedding 0.6B البحث الدلالي.","models"),
    ("Whisper","openai.svg","Optional whisper.cpp transcription saves searchable text and segment times.","يحفظ التفريغ الاختياري بواسطة whisper.cpp نصًا قابلًا للبحث وتوقيت المقاطع.","processing"),
    (".NET","net.svg","ASP.NET Core 11 serves the API and checks tenant and collection access.","تدير ASP.NET Core 11 واجهة التطبيق وتتحقق من المؤسسة وصلاحيات المجموعات.","security"),
    ("PostgreSQL","pg-small.png","Stores extracted passages, versions and history. Keep originals separately.","تحفظ القاعدة المقاطع المستخرجة والإصدارات والسجل. احتفظ بالأصول منفصلة.","knowledge"),
    ("React","react.svg","Renders the bilingual web workspace and the source drawer.","تعرض مساحة العمل ولوحة المصادر باللغتين.","knowledge"),
    ("TypeScript","typescript.svg","Defines the web client’s document, citation and workflow data types.","تحدّد أنواع بيانات المستندات والاستشهادات والمسارات في الواجهة.","automation"),
    ("Node.js","nodejs.svg","Runs npm and the dashboard build tools on the development machine.","يشغّل npm وأدوات بناء لوحة التحكم على جهاز التطوير.","quickstart"),
    ("llama.cpp",None,"Runs separate local servers for generation and text embeddings.","يشغّل خادمين محليين منفصلين للتوليد والتضمين.","models"),
    ("Tesseract",None,"Reads printed Arabic and English text from images with local language data.","يقرأ النص العربي والإنجليزي المطبوع من الصور بملفات لغة محلية.","processing"),
    ("Poppler",None,"Converts scanned PDF pages to images for optical character recognition.","يحوّل صفحات PDF الممسوحة إلى صور لقراءة نصوصها.","processing"),
    ("FFmpeg",None,"Converts optional recording formats into the local transcriber’s audio format.","يحوّل صيغ التسجيلات الإضافية إلى الصيغة التي تقبلها أداة التفريغ.","processing"),
    ("EF Core","ef.png","Maps Knowledge and Automation records to PostgreSQL through Npgsql.","يربط بيانات المعرفة والمسارات بجداول PostgreSQL عبر Npgsql.","quickstart"),
    ("Vite","vitejs.svg","Builds the dashboard and serves the local development interface.","يبني لوحة التحكم ويقدّم واجهة التطوير المحلية.","quickstart"),
    ("Tailwind CSS","tailwindcss.svg","Styles the responsive web workspace alongside its component styles.","ينسّق واجهة الويب المتجاوبة مع أنماط مكوّناتها.","quickstart"),
]


def tech_strip():
    items = ''.join(f'<a href="#tech-{i}" {motion_attrs(name)}><img src="../assets/tech/{file}" width="32" height="32" alt=""/><bdi>{name}</bdi></a>'
                    for i,(name,file,*_) in enumerate(TOOLS[:7]))
    return f'<div class="wrap technologies">{items}<a href="https://github.com/GhaylStack/ghayl-ai" {motion_attrs("GitHub")}><img src="../assets/tech/github.png" width="32" height="32" alt=""/>GitHub</a></div>'


def resources_grid():
    links = [
        ("bolt", "Quick start", "البدء السريع", "Install dependencies and verify the first sign-in.", "ثبّت المتطلبات وتحقّق من أول تسجيل دخول.", guide("quickstart")),
        ("library", "Handbook", "التوثيق", "Browse all seven guides in English and Arabic.", "تصفّح الأدلة السبعة بالعربية والإنجليزية.", f"../docs/{LANG}/"),
        ("source", "First citation", "أول استشهاد", "Compare an answer with the original passage.", "قارن الإجابة بالمقطع الأصلي في المستند.", guide("knowledge", 7)),
        ("layers", "Local models", "النماذج المحلية", "Prepare the models for retrieval and generation.", "جهّز نموذجَي البحث وتوليد الإجابة.", guide("models")),
        ("shield", "Access and privacy", "الصلاحيات والخصوصية", "Check who can read a collection and its history.", "راجع من يستطيع قراءة المجموعة وسجلّ الإجابات.", guide("security")),
        ("workflow", "GitHub", "GitHub", "Explore the source and report an issue.", "تصفّح الشيفرة وأبلغ عن المشكلات.", "https://github.com/GhaylStack/ghayl-ai"),
    ]
    cards = ''.join(f'<article class="card"><div class="card-icon">{icon(symbol)}</div>'
                    f'<h3><a href="{url}">{t(en,ar)}<span class="arr" aria-hidden="true">{NEXT}</span></a></h3>'
                    f'{p(de,da)}</article>' for symbol,en,ar,de,da,url in links)
    return f'''<section id="launch" class="section wrap"><small><bdi>GHAYL AI</bdi> / {t("DOCUMENTATION","التوثيق")}</small>
{h("Start with Ghayl AI","ابدأ مع غيل AI")}<div class="cards">{cards}</div></section>'''


def setup(pages):
    details = release_details()
    if not details:
        return '<section class="section wrap" id="status">' + p("Release verification is pending.", "التحقّق من الإصدار قيد المراجعة.") + '</section>'
    title = heading(5, ("LOCAL SETUP", "التشغيل المحلي"), ("Run Ghayl AI in three steps.", "شغّل غيل AI في ثلاث خطوات."),
                    ("The verified setup uses Linux x86-64. Prepare PostgreSQL and llama.cpp first. The two model downloads use about 3.38 GB.",
                     "اختُبر التشغيل على Linux x86-64. جهّز PostgreSQL وخادم llama.cpp أولًا. يشغل ملفّا النموذجين نحو 3.38 غيغابايت."))
    command = next(b for b in pages['quickstart']['blocks'] if b['type']=='code' and b['text'].startswith("python3 scripts/prepare-local.py --skip-media"))
    example = render_blocks([command])[0]
    return f'''<section class="section wrap" id="status">{title}
<ol class="run-steps"><li>{t("Verify the package","تحقّق من الحزمة")}</li><li>{t("Configure the database","اضبط قاعدة البيانات")}</li><li>{t("Start and sign in","شغّل وسجّل الدخول")}</li></ol>
<div class="split"><div><a class="btn btn-primary" href="{guide('quickstart')}">{t("Full setup guide","دليل التشغيل الكامل")}{NEXT}</a></div>
<div class="launch">{h("From the extracted directory","داخل مجلد المصدر",3)}
{p("Set the database connection privately and replace the server path. This starts the app without optional media setup.",
   "اضبط اتصال قاعدة البيانات بشكل خاص واستبدل مسار الخادم. يتجاوز هذا الإعداد تجهيز أدوات الوسائط الاختيارية.")}
{example}</div></div></section>'''


def currents():
    # The family site's wadi contours. Keep the paths decorative and outside the text flow.
    paths = []
    for n in range(23):
        d = (f"M-40 {270+5*n} C250 {480-4*n} 370 {70+11*n} 615 {205+3*n} "
             f"S980 {345-11*n} 1240 {90+6*n}")
        paths.append(f'<path d="{d}"/>')
        if n in (2, 10, 19):
            paths.append(f'<path class="glint" style="animation-delay:-{n*.43:.2f}s" d="{d}"/>')
    return '<svg class="current" viewBox="0 0 1200 500" preserveAspectRatio="none" aria-hidden="true">' + ''.join(paths) + '</svg>'


def handoff():
    return f'''<section id="start-project" class="wrap handoff"><div>
<small>{t("GETTING STARTED","دليل البدء")}</small>
{h("Build your first collection","أنشئ مجموعتك الأولى")}
{p("Add a sample policy, set permissions and check your first answer against the source.",
   "أضف سياسة تجريبية، وحدّد من يستطيع قراءتها، ثم طابق أول إجابة مع المصدر.")}
</div><a class="btn btn-primary" href="{guide('knowledge',7)}">{t("Open the guide","افتح الدليل")}{NEXT}</a></section>'''


def compare_periods():
    """Illustrate a change to one clause without implying approval to dispose of a file."""
    tracks = "".join(
        f'<div><bdi>v{revision}</bdi><span class="period-track"><i style="--period:{years}"></i></span>'
        f'<bdi>{years}</bdi></div>'
        for revision, years in [(1, 7), (2, 8)])
    return f'''<details class="proof-compare">
  <summary id="proof-change">{icon("layers")}{t("Compare the two versions", "قارن بين الإصدارين")}</summary>
  <p>{t("Both periods start when the file closes. Neither version names an approver.",
         "تبدأ المدّتان يوم إغلاق الملف. لا يسمّي أيّ من الإصدارين جهة الموافقة.")}</p>
  <div class="periods" aria-hidden="true" dir="ltr">{tracks}</div>
  <p class="period-static">{t("The first period lasts seven years. The new one lasts eight.",
                               "مدة الحفظ سبع سنوات في الإصدار الأول وثماني سنوات في الثاني.")}</p>
  <div class="period-control" hidden>
    <span id="year-label">{t("Years since closure", "سنوات منذ الإغلاق")}</span>
    <bdi id="year-value" dir="ltr">7</bdi>
    <input id="proof-years" aria-labelledby="year-label" type="range" min="0" max="9" value="7" step="1" dir="ltr"/>
    <output for="proof-years"></output>
  </div>
</details>'''


def source_example():
    """Three self-contained readings of the demo, also usable offline without scripts."""
    cases = [
        ("retention", t("Duration", "المدة"), 1,
         t("How long do we keep a closed file?", "كم نحتفظ بالملف بعد إغلاقه؟"),
         t("Seven years", "سبع سنوات"),
         t("Count from the day the file closes.", "تبدأ المدة من يوم إغلاق الملف.")),
        ("revision", t("Revision", "تعديل النص"), 2,
         t("What changed in the second version?", "ما الذي تغيّر في الإصدار الثاني؟"),
         t("Eight years", "ثماني سنوات"),
         t("The period changed. The start date stayed the same.", "تغيّرت المدة وبقي تاريخ بدايتها كما هو.")),
        ("approval", t("Approval", "الموافقة"), 1,
         t("Who can approve disposal?", "من يملك صلاحية الموافقة على الإتلاف؟"),
         t("Unspecified", "غير محدّد"),
         t("The policy names no approver.", "لا تسمّي السياسة جهة الموافقة.")),
    ]
    controls, slides = [], []
    for i, (key, tab, version, question, answer, note) in enumerate(cases):
        controls.append(f'<label><input type="radio" name="proof" value="{key}"{" checked" if i == 0 else ""}/><span>{tab}</span></label>')
        period = t("seven years", "سبع سنوات") if version == 1 else t("eight years", "ثماني سنوات")
        if key != "approval":
            period = f'<mark>{period}</mark>'
        clause = t(f"Keep records for {period} from the date the file is closed.",
                   f"تُحفظ السجلات لمدة {period} من تاريخ إغلاق الملف.")
        link = f'<a href="demo/#{key}">{t("Check this example","تحقّق من المثال")}{NEXT}</a>' if release_details() else ""
        slides.append(f'''<div class="proof-slide" data-reading="{key}">
  <div class="proof-question">{question}</div>
  <strong>{answer}</strong>
  <p>{note}</p>
  <div class="proof-paper">
    <div>{icon("source")}{t("Records retention policy","سياسة الاحتفاظ بالسجلات")} <bdi dir="ltr">v{version}</bdi></div>
    <blockquote>{clause}</blockquote>
  </div>
  {link}
</div>''')
    return f'''<div class="proof">
  <div class="proof-caption"><img src="../assets/ghayl-ai.svg" width="26" height="28" alt=""/>
    {t("Fictional policy · Sample answers","سياسة افتراضية · إجابات توضيحية")}</div>
  <fieldset><legend>{t("Choose a question","اختر سؤالًا")}</legend>{"".join(controls)}</fieldset>
  <div aria-live="polite">{"".join(slides)}</div>
  {compare_periods()}
</div>'''


def transcript_example():
    """An illustrated, text-only exercise. Keep the complete transcript readable without scripts."""
    excerpts = [
        ("00:12", t("We have two versions of the inventory. Which one should we send?",
                    "لدينا نسختان من الجرد. أيّهما نُرسل؟")),
        ("00:36", t("The archive team needs a copy before the weekend.",
                    "يحتاج فريق الأرشيف إلى نسخة قبل نهاية الأسبوع.")),
        ("00:52", t("Can we finish the review by Thursday?",
                    "هل يمكننا إنهاء المراجعة بحلول يوم الخميس؟")),
        ("01:14", t("We’ll send the draft inventory on Thursday. The final version still needs review.",
                    "سنرسل مسوّدة الجرد يوم الخميس. النسخة النهائية لا تزال بحاجة إلى مراجعة.")),
        ("01:32", t("Let’s mark the file as a draft so the team knows what to expect.",
                    "لنُسمِّ الملف مسوّدة حتى يعرف الفريق أيّ نسخة استلم.")),
    ]
    # A small, deterministic illustration. Each passage has its own contour.
    envelopes = [
        [2, 6, 5, 15, 8, 27, 23, 31, 12, 19, 6, 9, 2, 4, 11, 9, 12, 5, 2, 1],
        [2, 4, 12, 22, 14, 19, 12, 7, 9, 21, 24, 34, 17, 27, 10, 9, 12, 3, 2, 1],
        [2, 7, 15, 18, 9, 20, 14, 5, 2, 10, 24, 12, 19, 14, 6, 8, 5, 2, 1, 3],
        [3, 6, 18, 12, 30, 23, 35, 40, 23, 31, 13, 9, 18, 30, 16, 27, 13, 5, 3, 2],
        [2, 8, 11, 20, 15, 27, 8, 12, 6, 8, 17, 24, 9, 14, 12, 8, 3, 6, 2, 1],
    ]
    cues, quotes = [], []
    for i, (time, text) in enumerate(excerpts):
        bars = "".join(f"M{x * 6 + 3} {44 - y}v{2 * y}" for x, y in enumerate(envelopes[i]))
        cues.append(f'''<button type="button" aria-pressed="{"true" if time == "01:14" else "false"}" aria-controls="cue-{i}">
          <svg aria-hidden="true" viewBox="0 0 120 88" preserveAspectRatio="none"><path d="{bars}" stroke="currentColor" stroke-width="3.5" stroke-linecap="round"/></svg>
          <bdi dir="ltr">{time}</bdi></button>''')
        quotes.append(f'<blockquote id="cue-{i}"><bdi dir="ltr">{time}</bdi> {escape(text)}</blockquote>')
    keywords = (t("Thursday", "الخميس"), t("inventory", "الجرد"), "01:14")
    samples = "".join(f'<button type="button" dir="auto">{s}</button>' for s in keywords)
    link = f'<a href="demo/#minutes">{t("Check the decision", "تحقّق من القرار")}{NEXT}</a>' if release_details() else ""
    return f'''<section class="wrap section transcript-lab" id="transcript" aria-labelledby="transcript-title">
  <div class="lab-intro">
    <small>{t("MEETING TRANSCRIPTS", "تفريغ الاجتماعات")}</small>
    <h2 id="transcript-title">{t("What’s due on Thursday?", "ماذا سنُسلّم يوم الخميس؟")}</h2>
    {p("A single word can change a deadline. Read the team’s actual promise before writing up the meeting.",
       "كلمة واحدة قد تغيّر ما تتوقّعه من الفريق. راجع ما اتفق عليه أعضاؤه قبل تدوين محضر الاجتماع.")}
    <div class="lab-find" hidden>
      <label for="sample-find">{t("Try a word or a timestamp", "جرّب كلمة أو توقيتًا")}</label>
      <div>{icon("search")}<input type="search" id="sample-find" dir="auto" autocomplete="off" spellcheck="false" maxlength="100"/>
        <button type="button" data-reset aria-label="{t('Clear search', 'مسح البحث')}">×</button></div>
      <div class="lab-keywords">{samples}</div>
    </div>
    {link}
  </div>
  <figure class="lab-tape">
    <figcaption>{icon("audio")}{t("Fictional meeting · Text only", "اجتماع افتراضي · نص فقط")}</figcaption>
    <div class="lab-wave" role="group" dir="ltr" aria-label="{t('Select a timestamp', 'اختر توقيتًا')}" hidden>{"".join(cues)}</div>
    <div class="lab-quotes" aria-live="polite" aria-atomic="true">
      {"".join(quotes)}
      <p hidden>{t("No matching passages. Try a shorter time or a different word.", "لا توجد مقاطع مطابقة. جرّب توقيتًا أقصر أو كلمة أخرى.")}</p>
    </div>
    <div class="lab-step" hidden>
      <button type="button" data-back aria-label="{t("Previous passage", "المقطع السابق")}">{NEXT}</button>
      <output></output>
      <button type="button" data-forward aria-label="{t("Next passage", "المقطع التالي")}">{NEXT}</button>
    </div>
  </figure>
  <p class="lab-note">{t("This illustration uses sample text. In the dashboard, searching within a saved transcript requires a build from source.",
      "يستخدم هذا المثال نصًا توضيحيًا. للبحث داخل تفريغ محفوظ في لوحة التحكم، شغّل نسخة مبنية من الشفرة المصدرية.")}</p>
</section>'''


def home(pages):
    actions = links = ""
    if release_details():
        version = release_details()[0]
        base = "https://github.com/GhaylStack/ghayl-ai/releases"
        actions = f'''<div class="actions">
<a class="btn btn-primary" href="demo/">{t("Try the demo","جرّب غيل الآن")}{NEXT}</a>
<a class="btn" href="{guide('quickstart')}">{t("Run locally","شغّل محليًا")}{NEXT}</a>
<div class="hero-archive">{release_links(hero=True)}
<a href="{base}/download/v{version}/SHA256SUMS" aria-label="{t('Verify SHA256','التحقق من البصمة')}" title="{t('Verify SHA256','التحقق من البصمة')}">{icon("shield")}</a></div></div>'''
        links = f'''<div class="support">
<div class="shortcuts"><a href="start/">{PLAY}{t("1-min setup","شرح في دقيقة")}</a>
<a href="#transcript">{t("Try a transcript","جرّب التفريغ")}</a>
<a href="../docs/{LANG}/">{t("Handbook","دليل المطوّر")}</a>
<button type="button" aria-controls="downloads" aria-expanded="false" hidden>{t("Release details","تفاصيل الإصدار")}<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="m6 9 6 6 6-6"/></svg></button></div>
<div id="downloads">{release_links(hero=True)}
<a href="{base}/download/v{version}/SHA256SUMS"><bdi>SHA256SUMS</bdi></a>
<a href="{base}/tag/v{version}">{t("Release notes","تفاصيل الإصدار")}</a>
<a href="#results">{t("Evaluation","نتائج التقييم")}</a>
<a href="{guide('models')}">{t("Local models","النماذج المحلية")}</a>
<a href="#status">{t("Run commands","أوامر التشغيل")}</a></div></div>'''
    return f'''<main id="main">
<section class="hero"><div class="wrap hero-grid">{currents()}
<div class="intro">
<div class="eyebrow"><i class="status-dot" aria-hidden="true"></i>{t("OPEN SOURCE · SELF-HOSTED","مفتوح المصدر · استضافة ذاتية")}</div>
<h1>{t("Ask your documents.","اسأل مستنداتك")}<br/><em>{t("Check the source.","وراجع المصدر")}</em></h1>
{p("Ask in Arabic or English. Open the exact passage behind an answer and check its version. You can run search and generation on your own servers.",
   "اطرح سؤالك بالعربية أو الإنجليزية. افتح النص الذي استندت إليه الإجابة وتحقّق من إصداره. يمكنك تشغيل البحث وتوليد الإجابات على خوادمك.", "hero-copy")}
{actions}
{links}
</div>
{source_example()}
</div></section>
{tech_strip()}{tour()}{transcript_example()}{getting_started()}{directory()}{architecture()}{technology()}{setup(pages)}{metrics()}{resources_grid()}{handoff()}</main>'''


if __name__ == "__main__":
    main()
