#!/usr/bin/env python3
"""Generate the standalone site from public-only content, using the Python standard library."""
from __future__ import annotations

from html import escape
from functools import lru_cache
from validate import release_errors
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
        return (f'<a class="btn" href="{download}ghayl-ai-{version}.tar.gz">'
                f'{t("Download","تنزيل")} <bdi>v{version}</bdi></a>')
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


def header(prefix, other):
    other_lang = "en" if LANG == "ar" else "ar"
    sections = [
        ("tour", "Tour", "الجولة"), ("features", "Features", "الميزات"),
        ("architecture", "Architecture", "المعمارية"), ("technology", "Tech", "التقنيات"),
        ("status", "Setup", "التشغيل"),
    ]
    if not release_details():
        sections = sections[1:]
    links = ''.join(f'<a href="{prefix}{LANG}/#{key}">{t(en,ar)}</a>' for key,en,ar in sections)
    return f'''<a class="skip" href="#main">{t("Skip to content","الانتقال إلى المحتوى")}</a>
<header class="site-header"><div class="wrap header-inner">
<a class="brand" href="{prefix}{LANG}/"><img src="{prefix}assets/ghayl-ai.svg" width="34" height="38" alt=""/><bdi dir="ltr">Ghayl AI</bdi></a>
<nav class="site-nav" id="site-nav" aria-label="{t('Primary navigation','التنقل الرئيسي')}">{links}<a href="{prefix}docs/{LANG}/">{t("Docs","التوثيق")}</a></nav>
<div class="header-controls">
<a class="control" data-language-link href="{other}" lang="{other_lang}" hreflang="{other_lang}" aria-label="{t('Read this page in Arabic','اقرأ هذه الصفحة بالإنجليزية')}">{t('العربية','English')}</a>
<a class="control" data-search-link href="{prefix}docs/{LANG}/#search" aria-keyshortcuts="Control+k Meta+k" aria-label="{t('Search documentation','البحث في التوثيق')}">{icon("search")}<kbd>Ctrl K</kbd></a>
<button type="button" class="control" data-theme-toggle aria-pressed="false" aria-label="{t('Toggle dark mode','تبديل الوضع الداكن')}" hidden>
<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true"><path class="moon" d="M20 15.5A8.5 8.5 0 0 1 8.5 4 8.5 8.5 0 1 0 20 15.5Z"/><g class="sun"><circle cx="12" cy="12" r="4"/><path d="M12 1v3m0 16v3M1 12h3m16 0h3M4 4l2 2m12 12 2 2M4 20l2-2M18 6l2-2"/></g></svg></button>
<a class="git" href="https://github.com/GhaylStack/ghayl-ai"><img src="{prefix}assets/tech/github.png" alt="GitHub" width="22" height="22"/></a></div>
</div></header>'''


def footer(prefix):
    return f'''<footer class="footer"><div class="wrap footer-row"><div>{bi("Ghayl AI · Local knowledge, with its sources.", "غيل AI · معرفة محلية، بمصادرها.")}</div><div class="footer-links"><a href="{prefix}docs/{LANG}/security/">{bi("Access boundaries", "حدود الوصول")}</a><a href="{prefix}docs/{LANG}/validation/">{bi("Validation notes", "ملاحظات التحقق")}</a><a href="{prefix}assets/release.json">{bi("Release record", "سجل الإصدار")}</a><a href="{prefix}assets/credits.txt">{bi("Image credits","مصادر الصور")}</a><a href="{prefix}assets/fonts/OFL.txt">{bi("Font license", "ترخيص الخط")}</a></div></div></footer>'''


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


def layout(title, content, prefix, other, description="", redirect=None):
    other_lang = "en" if LANG == "ar" else "ar"
    search = "" if 'id="search-query"' in content else search_box(prefix, modal=True)
    robots = "index,follow" if release_details() else "noindex,nofollow"
    redirect_data = ""
    if redirect:
        redirect_data = f' data-redirect-ar="{escape(redirect["ar"],quote=True)}" data-redirect-en="{escape(redirect["en"],quote=True)}"'
    meta = ""
    if 'class="hero"' in content:
        url = f"https://ghaylstack.github.io/ghayl-ai/{LANG}/"
        summary = t("Search your own documents in Arabic and English and inspect each citation.",
                    "ابحث في مستنداتك بالعربية والإنجليزية وراجع مصدر كل إجابة.")
        meta = (f'<link rel="canonical" href="{url}"/><meta property="og:url" content="{url}"/>'
                f'<meta property="og:title" content="Ghayl AI · {escape(title)}"/>'
                f'<meta property="og:description" content="{summary}"/>'
                '<meta property="og:type" content="website"/>'
                '<meta property="og:image" content="https://ghaylstack.github.io/ghayl-ai/assets/wadi-800.webp"/>')
    return f'''<!doctype html>
<html lang="{LANG}" dir="{t('ltr','rtl')}"{redirect_data}><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/><meta name="color-scheme" content="light dark"/><meta name="robots" content="{robots}"/><meta name="description" content="{escape(description or t('Search your documents in Arabic and English and inspect the cited sources.','ابحث في مستنداتك بالعربية والإنجليزية وراجع المصادر التي تستند إليها الإجابات.'),quote=True)}"/><title>{escape(title)} · Ghayl AI</title>{meta}<link rel="alternate" hreflang="{other_lang}" href="{other}"/><link rel="icon" href="{prefix}assets/ghayl-ai.svg" type="image/svg+xml"/><link rel="stylesheet" href="{prefix}assets/site.css?v=journey1"/><script>try{{document.documentElement.dataset.theme=localStorage.getItem('ghayl.site.theme')||(matchMedia('(prefers-color-scheme: dark)').matches?'dark':'light')}}catch{{}}</script><script defer src="{prefix}assets/site.js?v=journey1"></script></head><body>{header(prefix,other)}{content}{footer(prefix)}{search}</body></html>'''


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


def document(slug, page):
    prefix = "../../../"
    body, toc = render_blocks(page["blocks"])
    nav = '<aside class="docs-nav" aria-label="' + t("Documentation topics", "موضوعات التوثيق") + '"><strong>' + t("DOCUMENTATION", "التوثيق") + '</strong><a href="../">' + t("All topics and search", "جميع الموضوعات والبحث") + '</a>' + ''.join(f'<a href="../{name}/"' + (' aria-current="page"' if name == slug else '') + '>' + escape(t(en, ar)) + '</a>' for name, en, ar in PAGES) + '</aside>'
    table_contents = '<nav class="page-toc" aria-label="' + t("On this page", "في هذه الصفحة") + '"><strong>' + t("On this page", "في هذه الصفحة") + '</strong><ul>' + ''.join(f'<li><a href="#{ident}">{escape(text)}</a></li>' for ident, text in toc) + '</ul></nav>'
    index = next(i for i, item in enumerate(PAGES) if item[0] == slug)
    neighbours = []
    for target, label in [(index-1,t("Previous", "السابق")), (index+1,t("Next", "التالي"))]:
        if 0 <= target < len(PAGES):
            name,en,ar=PAGES[target];neighbours.append(f'<a href="../{name}/">{label}: {escape(t(en,ar))}</a>')
    downloads = release_links() if slug == "quickstart" else ""
    content = f'<main id="main" class="wrap docs-layout">{nav}<article class="doc-content"><div class="eyebrow">{t("GHAYL AI DOCUMENTATION", "توثيق غيل AI")}</div><h1>{escape(page["title"])}</h1>{downloads}{table_contents}{body}'
    if slug == "validation":
        content += release_evidence(prefix)
    content += source_note(slug,prefix) + '<div class="doc-next">' + ''.join(neighbours) + '</div></article></main>'
    other = f'../../{"en" if LANG=="ar" else "ar"}/{slug}/'
    return layout(page["title"],content,prefix,other,page["description"])


def docs_index(pages):
    title=t("Ghayl AI handbook", "دليل غيل AI")
    search = '<section id="search" class="search-panel">' + search_box("../../") + '</section>'
    groups = [
        ("Start here", "ابدأ هنا", ["quickstart", "knowledge"]),
        ("Work with documents", "العمل على المستندات", ["processing", "automation"]),
        ("Operate and verify", "التشغيل والتحقق", ["security", "models", "validation"]),
    ]
    cards = ""
    for en, ar, slugs in groups:
        cards += h(en, ar) + '<div class="topic-grid">'
        for slug in slugs:
            page = pages[slug]
            cards += f'<article class="card"><h3><a href="{slug}/">{escape(page["title"])}</a></h3><p>{escape(page["description"])}</p></article>'
        cards += '</div>'
    content=f'<main id="main" class="wrap docs-index"><div class="eyebrow">Ghayl AI</div><h1>{title}</h1>' + p("Run Ghayl AI, check your first citation or configure a local model.","شغّل غيل AI، أو راجع أول استشهاد، أو اضبط نموذجًا محليًا.","lead") +search+'<section class="topics" aria-label="'+t("All topics","جميع الموضوعات")+'">'+cards+'</section></main>'
    return layout(title,content,"../../",f'../{"en"if LANG=="ar"else"ar"}/')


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


def heading(index, label, title, intro):
    return (f'<div class="section-heading"><div class="eyebrow"><bdi>{index:02}</bdi> / {t(*label)}</div>'
            f'{h(*title)}{p(*intro)}</div>')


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
<a href="{guide('validation')}">{evaluation["completed"]} {t("fixed test questions","سؤالًا تجريبيًا ثابتًا")} {t("→","←")}</a></div>{figures}</section>'''


def tour():
    if not release_details():
        return ""
    labels = [
        ("example", "Ask Ghayl", "اسأل غيل"),
        ("workflow", "Workflow history", "سجل المسارات"),
        ("audio", "Recordings", "التسجيلات"),
    ]
    choices = ''.join(f'<button type="button" aria-controls="scene-{key}" aria-pressed="{str(key=="example").lower()}">{t(en,ar)}</button>'
                      for key, en, ar in labels)
    gallery = ""
    for key, title, copy, target in [
        ("workflow", ("Inspect a run", "راجع نتيجة المسار"),
         ("Open the retrieved source from a saved run. If its version or your access changes, the affected result is hidden.",
          "افتح المصدر من سجل تشغيل المسار. إذا تغيّر الإصدار أو سُحبت صلاحيتك، يحجب النظام النتيجة التي اعتمدت على هذا المصدر."),
         guide("automation", 2)),
        ("audio", ("Search a recording", "ابحث في تسجيل"),
         ("Save the transcript and segment times in your library. Keep the original audio to check names and numbers.",
          "احفظ التفريغ وتوقيت المقاطع في المكتبة. احتفظ بالتسجيل الأصلي لمراجعة الأسماء والأرقام."),
         guide("processing", 2)),
    ]:
        path = f"../assets/tour/{key}-{LANG}.png"
        w, height = (390, 844) if LANG == "ar" else (1440, 1000)
        gallery += f'''<figure class="scene capture" id="scene-{key}">
<a href="{path}" aria-label="{t("Open full screenshot","افتح اللقطة كاملة")}"><img loading="lazy" src="{path}" width="{w}" height="{height}" alt="{t(*title)}"/></a>
<figcaption><small>{t("Earlier web capture · Sample data","لقطة سابقة لواجهة الويب · بيانات تجريبية")}</small>
{h(*title,3)}{p(*copy)}<a href="{target}">{t("Read the guide →","اقرأ الدليل ←")}</a></figcaption></figure>'''
    title = heading(1, ("PRODUCT TOUR", "جولة في المنتج"),
                    ("Follow an answer to its source.", "تتبّع الإجابة إلى مصدرها."),
                    ("Start with a sample policy, then explore two screens from the web app.",
                     "ابدأ بسياسة تجريبية، ثم استكشف شاشتين من تطبيق الويب."))
    return f'''<section class="wrap section" id="tour">{title}
<div class="choices" data-switcher role="group" aria-label="{t("Choose a view","اختر العرض")}" hidden>{choices}</div>
<div class="scene case" id="scene-example">
<div class="case-question">
<small>{t("Illustrative example · Fictional policy","مثال توضيحي · سياسة افتراضية")}</small>
{h("How long do we keep records?", "كم نحتفظ بالسجلات؟",3)}
<div class="answer"><img src="../assets/ghayl-ai.svg" alt="" width="30" height="32"/>
<div><strong dir="ltr">Ghayl AI</strong>{p("Seven years from the date the file closes.", "سبع سنوات من تاريخ إغلاق الملف.")}</div></div>
<a href="#citation">{t("Inspect citation [1] →","راجع الاستشهاد [1] ←")}</a>
</div>
<div class="clause" id="citation" tabindex="-1">
<div class="clause-top">{icon("source")} <b>{t("Records policy","سياسة حفظ السجلات")}</b><bdi>{t("Version 1","الإصدار 1")}</bdi></div>
<blockquote>{t("Keep records for seven years","تُحفظ السجلات سبع سنوات")} <mark>{t("from the date the file closes.","من تاريخ إغلاق الملف.")}</mark></blockquote>
<details><summary>{t("Who approves disposal?","من يعتمد إتلاف السجلات؟")}</summary>
{p("The policy names no approver. With only this source, the assistant should decline to name one.",
   "لم تسمِّ السياسة من يعتمد الإتلاف. إذا كانت المصدر الوحيد، فالمتوقع أن يمتنع المساعد عن تحديد شخص.")}</details>
<a href="{guide('knowledge',7)}">{t("Reproduce this example locally →","طبّق المثال محليًا ←")}</a>
</div></div>{gallery}</section>'''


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
        ("assistant","source","Cited answers","إجابات بمصادرها",
         "Ask in Arabic or English. Open a passage and check the document version, page or section.",
         "اسأل بالعربية أو الإنجليزية، ثم افتح المقطع وراجع إصدار المستند والصفحة أو القسم.","knowledge",4),
        ("assistant","library","Summaries and fields","التلخيص والاستخراج",
         "Select one document of up to 24,000 characters to summarize or extract fields such as dates.",
         "اختر مستندًا لا يتجاوز 24 ألف حرف لتلخيصه أو استخراج حقول منه مثل التواريخ.","knowledge",3),
        ("operations","workflow","Knowledge workflows","مسارات المعرفة",
         "Review and start up to eight steps manually. Choose what happens when a step finds no evidence.",
         "راجع ما يصل إلى ثماني خطوات ثم شغّلها يدويًا. حدّد المسار التالي عند غياب الدليل.","automation",1),
        ("operations","library","Local folders","المجلدات المحلية",
         "Import and refresh files from an approved folder. External account connectors use simulated data only.",
         "استورد ملفات مجلد معتمد وحدّثها يدويًا. تعمل موصلات الحسابات الخارجية ببيانات محاكاة فقط.","automation",4),
        ("operations","language","Scans and recordings","الصور والتسجيلات",
         "Read printed pages or transcribe an uploaded recording with local tools. Check the result against the original.",
         "اقرأ الصفحات المطبوعة أو فرّغ تسجيلًا مرفوعًا بأدوات محلية. راجع النتيجة مع الأصل.","processing",1),
    ]
    filters = ''.join(f'<button type="button" data-group="{key}" aria-pressed="{str(key=="all").lower()}">{t(en,ar)}</button>'
                      for key,en,ar in groups)
    items = ''.join(f'<article class="card" data-category="{group}"><div class="card-icon">{icon(symbol)}</div>'
                    f'<h3><a href="{guide(doc,section)}">{t(en,ar)} <span aria-hidden="true">{t("↗","↖")}</span></a></h3>'
                    f'{p(de,da)}</article>' for group,symbol,en,ar,de,da,doc,section in cards)
    title = heading(2, ("FEATURE DIRECTORY","دليل الميزات"), ("What can you do with Ghayl AI?", "ماذا يمكنك أن تفعل مع غيل AI؟"),
                    ("Choose a task to open its guide.", "اختر المهمة لفتح شرحها في الدليل."))
    return f'''<section id="features" class="section tinted"><div class="wrap">{title}
<div class="choices" role="group" data-filter aria-label="{t("Filter features","تصفية الميزات")}" hidden>{filters}</div>
<div class="cards">{items}</div></div></section>'''


def architecture():
    title = heading(3, ("ARCHITECTURE","المعمارية"), ("How a question travels.","كيف يصل السؤال إلى إجابة؟"),
                    ("The web app sends a question to your local API. Each request uses the current user’s permissions.",
                     "ترسل واجهة الويب السؤال إلى خادم مؤسستك. يخضع كل طلب لصلاحيات المستخدم الحالية."))
    nodes = [
        ("React", "Ask in the browser", "السؤال من المتصفح", "Select a collection and write the full question.", "اختر مجموعة واكتب السؤال كاملًا.", "react.svg"),
        ("ASP.NET Core 11", "Check access", "فحص الصلاحيات", "Limit retrieval to readable, current documents.", "يقصر الخادم البحث على الإصدارات التي يحق لك قراءتها.", "net.svg"),
        ("PostgreSQL", "Retrieve evidence", "استرجاع الدليل", "Rank passages by words, meaning or both.", "يرتّب التطبيق المقاطع بالكلمات أو بالمعنى أو بكليهما.", "pg-small.png"),
        ("Qwen · llama.cpp", "Generate and verify", "التوليد والتحقق", "Check citations and access again before saving.", "يعيد الخادم فحص الاستشهادات والصلاحيات قبل الحفظ.", "qwen-color.svg"),
    ]
    steps = "".join(f'<li><img loading="lazy" src="../assets/tech/{file}" alt="" width="36" height="36"/>'
                    f'<bdi>{name}</bdi>{h(en,ar,3)}{p(de,da)}</li>' for name,en,ar,de,da,file in nodes)
    return f'''<section class="section wrap" id="architecture">{title}<ol class="path">{steps}</ol>
<div class="support"><a href="{guide('security',2)}">{t("When access changes","عند تغيّر الصلاحيات")}</a>
<a href="{guide('knowledge',6)}">{t("When evidence is missing","عند غياب الدليل")}</a></div></section>'''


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
    items = ''.join(f'<a href="#tech-{i}"><img src="../assets/tech/{file}" width="32" height="32" alt=""/><bdi>{name}</bdi></a>'
                    for i,(name,file,*_) in enumerate(TOOLS[:7]))
    return f'<div class="wrap technologies">{items}</div>'


def technology():
    title = heading(4, ("TECHNOLOGY","التقنيات"), ("Inside the local stack.", "تقنيات التشغيل المحلي."),
                    ("Select a component to see its role and related documentation.",
                     "اختر مكوّنًا لمعرفة دوره وفتح الدليل المرتبط به."))
    tiles = ""
    for i,(name,file,en,ar,doc) in enumerate(TOOLS):
        mark = (f'<img loading="lazy" src="../assets/tech/{file}" width="32" height="32" alt=""/>' if file
                else icon({"llama.cpp":"workflow","Tesseract":"language","Poppler":"source","FFmpeg":"workflow"}[name]))
        tiles += f'''<details class="tool" id="tech-{i}"><summary>{mark}<bdi>{name}</bdi></summary>
{p(en,ar)}<a href="{guide(doc)}">{t("Related guide →","الدليل المرتبط ←")}</a></details>'''
    return f'<section id="technology" class="section tinted"><div class="wrap">{title}<div class="tools">{tiles}</div></div></section>'


def setup(pages):
    details = release_details()
    if not details:
        return '<section class="section wrap" id="status">' + p("Release verification is pending.", "التحقّق من الإصدار قيد المراجعة.") + '</section>'
    title = heading(5, ("GET STARTED", "ابدأ هنا"), ("Run Ghayl AI locally.", "شغّل غيل AI محليًا."),
                    ("The verified setup uses Linux x86-64. Prepare PostgreSQL and llama.cpp first. The two model downloads use about 3.38 GB.",
                     "اختُبر التشغيل على Linux x86-64. جهّز PostgreSQL وخادم llama.cpp أولًا. يشغل ملفّا النموذجين نحو 3.38 غيغابايت."))
    command = next(b for b in pages['quickstart']['blocks'] if b['type']=='code' and b['text'].startswith("python3 scripts/prepare-local.py --skip-media"))
    example = render_blocks([command])[0]
    return f'''<section class="section wrap" id="status"><div class="split"><div>{title}
<a class="btn btn-primary" href="{guide('quickstart')}">{t("Full setup guide →","دليل التشغيل الكامل ←")}</a></div>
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


def home(pages):
    resources = links = ""
    if release_details():
        version = release_details()[0]
        base = "https://github.com/GhaylStack/ghayl-ai/releases"
        resources = (f'<a href="{base}/tag/v{version}">{t("Release notes","تفاصيل الإصدار")}</a>'
                     f'<a href="{base}/download/v{version}/SHA256SUMS">SHA256SUMS</a>')
        links = f'<a href="#tour">{t("Explore the workspace","جولة في الواجهات")}</a><a href="#results">{t("Evaluation","نتائج التقييم")}</a>'
    return f'''<main id="main">
<section class="hero"><div class="wrap hero-grid">{currents()}
<div class="intro">
<div class="eyebrow">{t("OPEN SOURCE · SELF-HOSTED AI","مفتوح المصدر · يعمل داخل مؤسستك")}</div>
<h1><bdi dir="ltr">Ghayl AI</bdi><br/><em>{t("Ask your documents.","اسأل مستنداتك.")}</em></h1>
{p("Ask in Arabic or English. Open the cited passage and check the version your team reviewed. Your documents and models stay on your infrastructure.",
   "اسأل بالعربية أو الإنجليزية، وافتح المقطع الذي استندت إليه الإجابة وتحقّق من الإصدار الذي راجعه فريقك. تبقى مستنداتك ونماذجك على خوادمك.", "hero-copy")}
<div class="actions"><a class="btn btn-primary" href="{guide('quickstart')}">{t("Run locally →","شغّل محليًا ←")}</a>{release_links(hero=True)}</div>
</div>
<div class="wadi"><img src="../assets/wadi-800.webp" width="800" height="800" fetchpriority="high"
srcset="../assets/wadi-480.webp 480w, ../assets/wadi-800.webp 800w, ../assets/wadi-1200.webp 1200w"
sizes="(max-width:510px) 91vw, (max-width:850px) 460px, (max-width:1275px) 41vw, 522px"
alt="{t("The Ghayl AI mark above an illuminated wadi","شعار غيل AI فوق مياه الوادي المضيئة")}"/>
<svg class="water" viewBox="0 0 420 420" aria-hidden="true"><path pathLength="100" d="M207 313 C194 316 184 319 201 321 S244 324 235 329 S161 340 178 345 S275 351 245 361 S145 375 183 384 S259 397 198 418"/><path pathLength="100" d="M210 314 C190 318 196 320 216 322 S254 327 230 332 S166 340 188 346 S273 350 252 361 S155 377 194 385 S269 399 221 420"/></svg>
</div>
<div class="support">{links}<a href="../docs/{LANG}/">{t("Handbook","دليل الاستخدام")}</a>{resources}</div>
</div></section>
{tech_strip()}{metrics()}{tour()}{directory()}{architecture()}{technology()}{setup(pages)}</main>'''


if __name__ == "__main__":
    main()
