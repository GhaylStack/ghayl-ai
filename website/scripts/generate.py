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


def callout(en, ar):
    return '<div class="callout">' + p(en, ar) + '</div>'


def table(headers, rows):
    return '<div class="table-wrap"><table class="release-table"><thead><tr>' + ''.join('<th scope="col">' + bi(*item) + '</th>' for item in headers) + '</tr></thead><tbody>' + ''.join('<tr>' + ''.join('<td>' + bi(*item) + '</td>' for item in row) + '</tr>' for row in rows) + '</tbody></table></div>'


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
    return f'''<a class="skip" href="#main">{bi("Skip to content", "الانتقال إلى المحتوى")}</a>
<header class="site-header"><div class="wrap header-inner">
<a class="brand" href="{prefix}{LANG}/"><img src="{prefix}assets/ghayl-ai.svg" width="34" height="38" alt=""/><bdi dir="ltr">Ghayl AI</bdi></a>
<nav class="site-nav" id="site-nav" aria-label="{t('Primary navigation','التنقل الرئيسي')}"><a href="{prefix}{LANG}/#tour">{bi("Tour","جولة")}</a><a href="{prefix}{LANG}/#features">{bi("Product", "المنتج")}</a><a href="{prefix}docs/{LANG}/">{bi("Documentation", "التوثيق")}</a><a href="{prefix}{LANG}/#status">{bi("Services", "الخدمات")}</a><a data-search-link href="{prefix}docs/{LANG}/#search">{bi("Search", "البحث")}</a><a href="https://github.com/GhaylStack/ghayl-ai">GitHub</a></nav>
<div class="header-controls"><a class="control" data-language-link href="{other}" lang="{other_lang}" hreflang="{other_lang}" aria-label="{t('Read this page in Arabic','اقرأ هذه الصفحة بالإنجليزية')}">{t('العربية','EN')}</a><button type="button" class="control" data-theme-toggle aria-pressed="false" aria-label="{t('Toggle dark mode','تبديل الوضع الداكن')}" hidden><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M20 15.5A8.5 8.5 0 0 1 8.5 4 8.5 8.5 0 1 0 20 15.5Z"/></svg></button><button type="button" class="control menu-toggle" data-menu-toggle aria-controls="site-nav" aria-expanded="false" aria-label="{t('Open navigation','فتح التنقل')}" hidden><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><path d="M4 6h16M4 12h16M4 18h16"/></svg></button></div></div></header>'''


def footer(prefix):
    return f'''<footer class="footer"><div class="wrap footer-row"><div>{bi("Ghayl AI · Local knowledge, with its sources.", "غيل AI · معرفة محلية، بمصادرها.")}</div><div class="footer-links"><a href="{prefix}docs/{LANG}/security/">{bi("Access boundaries", "حدود الوصول")}</a><a href="{prefix}docs/{LANG}/validation/">{bi("Validation notes", "ملاحظات التحقق")}</a><a href="{prefix}assets/release.json">{bi("Release record", "سجل الإصدار")}</a><a href="{prefix}assets/credits.txt">{bi("Image credits","مصادر الصور")}</a><a href="{prefix}assets/fonts/OFL.txt">{bi("Font license", "ترخيص الخط")}</a></div></div></footer>'''


def layout(title, content, prefix, other, description="", redirect=None):
    other_lang = "en" if LANG == "ar" else "ar"
    robots = "index,follow" if release_details() else "noindex,nofollow"
    redirect_data = ""
    if redirect:
        redirect_data = f' data-redirect-ar="{escape(redirect["ar"],quote=True)}" data-redirect-en="{escape(redirect["en"],quote=True)}"'
    return f'''<!doctype html>
<html lang="{LANG}" dir="{t('ltr','rtl')}"{redirect_data}><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/><meta name="color-scheme" content="light dark"/><meta name="robots" content="{robots}"/><meta name="description" content="{escape(description or t('Search your documents in Arabic and English and inspect the cited sources.','ابحث في مستنداتك بالعربية والإنجليزية وراجع المصادر التي تستند إليها الإجابات.'),quote=True)}"/><title>{escape(title)} · Ghayl AI</title><link rel="alternate" hreflang="{other_lang}" href="{other}"/><link rel="icon" href="{prefix}assets/ghayl-ai.svg" type="image/svg+xml"/><link rel="stylesheet" href="{prefix}assets/site.css"/><script>try{{document.documentElement.dataset.theme=localStorage.getItem('ghayl.site.theme')||(matchMedia('(prefers-color-scheme: dark)').matches?'dark':'light')}}catch{{}}</script><script defer src="{prefix}assets/site.js"></script></head><body>{header(prefix,other)}{content}{footer(prefix)}</body></html>'''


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
    lines = ''.join('<li>' + (f'<a href="{escape(source_base+path,quote=True)}"><code>{escape(path)}</code></a>' if source_base else f'<code dir="ltr">{escape(path)}</code>') + '</li>' for path in paths)
    return f'''<section class="source-note"><h2>{t('Source and evidence references','مراجع المصدر والدليل')}</h2>{p("These files describe the reviewed application revision. Each measurement applies to the specific configuration and revision tested.", "توضح هذه الملفات سلوك النسخة التي خضعت للمراجعة. تخص كل نتيجة الإعداد والنسخة اللذين اختُبرا.")}<p><code dir="ltr">{escape(source['reviewedCommit'])}</code></p><ul>{lines}</ul><p><a href="{prefix}content/source-map.json">{t('Reviewed source map','خريطة المصدر المراجع')}</a> · <a href="{prefix}assets/release.json">{t('Release and acceptance record','سجل الإصدار والقبول')}</a></p></section>'''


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
    content = f'<main id="main" class="wrap docs-layout">{nav}<article class="doc-content"><div class="eyebrow">{t("GHAYL AI DOCUMENTATION", "توثيق غيل AI")}</div><h1>{escape(page["title"])}</h1>{table_contents}{body}'
    if slug == "quickstart":
        content += release_links()
    if slug == "validation":
        content += release_evidence(prefix)
    content += source_note(slug,prefix) + '<div class="doc-next">' + ''.join(neighbours) + '</div></article></main>'
    other = f'../../{"en" if LANG=="ar" else "ar"}/{slug}/'
    return layout(page["title"],content,prefix,other,page["description"])


def docs_index(pages):
    title=t("Documentation", "التوثيق")
    search=f'''<section id="search" class="search-panel"><h2>{t('Search the documentation','ابحث في التوثيق')}</h2><form class="docs-search" role="search" action="./" method="get" data-search-index="../search-{LANG}.json"><label for="search-query">{t('Search words','كلمات البحث')}</label><div class="search-row"><input id="search-query" name="q" type="search" maxlength="160" autocomplete="off" placeholder="{t('Try: permissions, OCR, model','جرّب: صلاحيات، تفريغ، نموذج')}"/><button class="btn" type="submit">{t('Search','ابحث')}</button></div></form><p class="search-status" role="status" aria-live="polite"></p><ul class="search-results"></ul><noscript><p>{t('Search needs JavaScript. All seven topics remain available below.','يحتاج البحث إلى JavaScript. تبقى الموضوعات السبعة كاملة متاحة أدناه.')}</p></noscript></section>'''
    cards=''.join(f'<article class="card"><h2><a href="{slug}/">{escape(page["title"])}</a></h2><p>{escape(page["description"])}</p></article>'for slug,page in pages.items())
    content=f'<main id="main" class="wrap docs-index"><div class="eyebrow">Ghayl AI</div><h1>{title}</h1>' + p("Seven practical topics. Every article has a complete Arabic and English page; code and commands stay in their technical reading direction.","سبعة موضوعات عملية. لكل مقالة صفحة عربية وإنجليزية كاملة، وتبقى الأكواد والأوامر باتجاه قراءتها التقني.","lead") +search+'<section class="topic-grid" aria-label="'+t("All topics","جميع الموضوعات")+'">'+cards+'</section></main>'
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
        homepage=home()
        for slug,_,_ in PAGES:homepage=homepage.replace(f'href="docs/{slug}.html"',f'href="../docs/{lang}/{slug}/"')
        homepage=homepage.replace('src="assets/', 'src="../assets/')
        write(f"{lang}/index.html",layout(t("Your knowledge within your workspace","معرفتك داخل مساحة عملك"),homepage,"../",f'../{"en"if lang=="ar"else"ar"}/'))
    LANG="ar"
    write("index.html",entry("ar/","en/",""))
    write("docs/index.html",entry("ar/","en/","../","Choose documentation language","اختر لغة التوثيق"))
    for slug,en,ar in PAGES:write(f"docs/{slug}.html",entry(f"ar/{slug}/",f"en/{slug}/","../",en,ar))
    write("404.html",not_found())
    write(".nojekyll","")
    print(f"Generated {len(PAGES)} topics in two independent languages, search indexes, and recovery/legacy entries.")


# The homepage has its own compact product composition below; article content is in content/{ar,en}.

def tour():
    if not release_details():
        return ""
    items = [
        ("workflow", "Inspect a saved workflow run", "راجع سجل تشغيل مسار المعرفة"),
        ("audio", "Turn a recording into a searchable document", "حوّل التسجيل إلى مستند قابل للبحث"),
    ]
    figures = ""
    for key, en, ar in items:
        path = f"../assets/tour/{key}-{LANG}.png"
        figures += (f'<figure><a href="{path}"><img loading="lazy" src="{path}" alt="{t(en,ar)}"/></a>'
                    f'<figcaption>{t(en,ar)}</figcaption></figure>')
    return figures


def technology():
    marks = [
        ("qwen-color.svg", "Qwen"), ("openai.svg", "Whisper"),
        ("net.svg", ".NET"), ("pg-small.png", "PostgreSQL"),
        ("react.svg", "React"), ("typescript.svg", "TypeScript"), ("nodejs.svg", "Node.js"),
    ]
    return "".join(f'<span><img src="../assets/tech/{file}" width="32" height="32" alt=""/><bdi>{name}</bdi></span>'
                   for file, name in marks)


def home():
    cards = [
        ("library", "Your document library", "مكتبة مستنداتك", "Organize text, Markdown, DOCX and text PDFs in private or shared collections.", "نظّم النصوص وملفات Markdown وDOCX وPDF النصية في مجموعات خاصة أو مشتركة.", "knowledge"),
        ("search", "Find by words or meaning", "ابحث بالكلمات أو المعنى", "Choose text, semantic or hybrid retrieval. The interface shows the active method and local-service availability.", "اختر البحث النصي أو الدلالي أو الهجين. تعرض الواجهة الطريقة الفعلية وتوافر الخدمات المحلية.", "knowledge"),
        ("source", "Answers with evidence", "إجابات مع دليلها", "Ask, summarize and extract with inspectable citations. Insufficient evidence and unavailable services are visible outcomes.", "اسأل ولخّص واستخرج مع استشهادات قابلة للفحص. يظهر نقص الدليل وتعطل الخدمة بوضوح.", "knowledge"),
        ("shield", "Private conversations", "محادثات خاصة", "Ask each question in full. Opening a past answer checks your access and the document version again.", "اكتب كل سؤال كاملًا. عند فتح إجابة سابقة يتحقق النظام مجددًا من صلاحيتك وإصدار المستند.", "security"),
        ("workflow", "Repeat a saved process", "كرّر خطوات محفوظة", "Review a saved plan, run it manually and check the outcome. Import documents from an approved local folder.", "راجع خطة محفوظة وشغّلها يدويًا وتحقق من النتيجة. واستورد مستندات من مجلد محلي معتمد.", "automation"),
        ("language", "Scans and recordings", "المسح والتسجيلات", "Read printed pages with Tesseract and Poppler, or transcribe recordings with whisper.cpp. Review names and numbers against the original.", "استخرج النص المطبوع باستخدام Tesseract وPoppler أو فرّغ التسجيلات باستخدام whisper.cpp. راجع الأسماء والأرقام في الأصل.", "processing"),
    ]
    card_html = ''.join(f'<article class="card"><div class="card-icon">{icon(key)}</div>{h(en,ar,3)}{p(desc_en,desc_ar)}<a href="docs/{doc}.html">{bi("Read the documentation →", "اقرأ التوثيق ←")}</a></article>' for key,en,ar,desc_en,desc_ar,doc in cards)
    checkpoint, result = measurement()
    states = [
        (("Document knowledge", "معرفة المستندات"), checkpoint, result),
        (("Automation", "الأتمتة"), ("Manual workflows", "مسارات تُشغّل يدويًا"), ("Import files from an approved local folder. The SharePoint, Drive, mail and ERP adapters use synthetic data in tests only.", "استورد ملفات من مجلد محلي معتمد. تستخدم موصلات SharePoint وDrive والبريد وERP بيانات اصطناعية في الاختبارات فقط.")),
        (("Scans and meetings", "المسح والاجتماعات"), ("Local tools required", "تحتاج إلى أدوات محلية"), ("Install Arabic and English OCR data and a multilingual Whisper model. Check the transcript against the audio, especially for dialects and overlapping speech.", "ثبّت بيانات التعرّف على النصوص بالعربية والإنجليزية ونموذج Whisper متعدد اللغات. طابق التفريغ مع الصوت، خصوصًا مع اللهجات وتداخل المتحدثين.")),
        (("Search", "البحث"), ("Text, semantic and hybrid", "نصي ودلالي وهجين"), ("Text search works without embeddings. Semantic and hybrid search require a separate embedding model.", "يعمل البحث النصي دون تضمينات. يحتاج البحث الدلالي والهجين إلى نموذج تضمين مستقل.")),
    ]
    details = release_details()
    if details:
        profiles = {"native": ("Linux x86_64 (native)", "Linux x86_64 (تشغيل أصلي)"), "compose": ("Compose", "Compose")}
        scope = ", ".join(t(*profiles[key]) for key in details[2])
        headline = t("Verified installation", "التثبيت المتحقق منه")
        note = f'<p class="small-note">{headline} · <bdi>{escape(scope)}</bdi></p>'
    else:
        note = p("Ghayl AI v1.0.0 is under verification. Download links are unavailable.", "يجري التحقق من غيل AI v1.0.0. روابط التنزيل غير متاحة حاليًا.", "small-note")
    resources = ""
    if details:
        version = details[0]
        base = "https://github.com/GhaylStack/ghayl-ai/releases"
        resources = (f'<a href="{base}/tag/v{version}">{t("Release notes","تفاصيل الإصدار")}</a>'
                     f'<a href="{base}/download/v{version}/SHA256SUMS">SHA256SUMS</a>')
    return f'''<main id="main">
<section class="hero"><div class="wrap hero-grid">
<div class="intro">
<div class="eyebrow">{t("SELF-HOSTED · ARABIC & ENGLISH","استضافة ذاتية · العربية والإنجليزية")}</div>
<h1><bdi dir="ltr">Ghayl AI</bdi><br/><em>{t("Ask your documents","اسأل مستنداتك")}</em></h1>
{p("Ask a question in Arabic or English. Open the cited passage, check the document version and share the source with your team.", "اطرح سؤالك بالعربية أو الإنجليزية، وافتح المقطع الذي استندت إليه الإجابة. تحقّق من إصدار المستند وشارك المصدر مع فريقك.", "hero-copy")}
<div class="actions"><a class="btn btn-primary" href="docs/quickstart.html">{t("Run locally →","شغّل محليًا ←")}</a>{release_links(hero=True)}</div>
</div>
<div class="wadi"><img src="../assets/wadi-800.webp" width="800" height="800" fetchpriority="high"
srcset="../assets/wadi-480.webp 480w, ../assets/wadi-800.webp 800w, ../assets/wadi-1200.webp 1200w"
sizes="(max-width:760px) 91vw, (max-width:1275px) 43vw, 545px"
alt="{t("Ghayl AI above an illuminated wadi","رمز Ghayl AI فوق مياه الوادي المضيئة")}"/>
<svg class="water" viewBox="0 0 420 420" aria-hidden="true"><path pathLength="100" d="M207 313 C194 316 184 319 201 321 S244 324 235 329 S161 340 178 345 S275 351 245 361 S145 375 183 384 S259 397 198 418"/><path pathLength="100" d="M210 314 C190 318 196 320 216 322 S254 327 230 332 S166 340 188 346 S273 350 252 361 S155 377 194 385 S269 399 221 420"/></svg>
</div>
<div class="support"><a href="#tour">{t("Explore the workspace","جولة في الواجهات")}</a>{resources}</div>
</div></section>
<div class="wrap technologies" id="technology">{technology()}</div>
<section class="section wrap" id="tour">{h("Inside Ghayl AI","داخل Ghayl AI")}
{p("Earlier live screens with sample data. Select a view to see it full size.", "لقطات من تشغيل سابق ببيانات تجريبية. اختر صورة لعرضها بالحجم الكامل.")}
<div class="screens">{tour()}</div></section>
<section id="features" class="section"><div class="wrap"><div class="section-heading">{bi("DOCUMENTS FIRST", "المستندات أولًا", "div", 'class="eyebrow"')}{h("A practical workspace for institutional knowledge", "مساحة عملية لمعرفة المؤسسة")}{p("The document, its owner and its current permissions remain part of every answer.", "يبقى المستند ومالكه وصلاحياته الحالية جزءًا من مسار كل إجابة.")}</div><div class="cards">{card_html}</div></div></section>
<section class="section tinted"><div class="wrap split"><div>{bi("A CLEAR PATH TO AN ANSWER", "مسار واضح إلى الإجابة", "div", 'class="eyebrow"')}{h("From document to evidence-backed work", "من المستند إلى عمل يستند إلى الدليل")}{p("Keep the deployment local while making the reasoning traceable to the material each user can access.", "أبقِ التشغيل محليًا، واجعل الإجابة قابلة للتتبع إلى المواد التي يحق لكل مستخدم الوصول إليها.")}{callout("Initial setup downloads dependencies and model weights. Document extraction, embedding and generation then use your configured local services.", "يحتاج الإعداد الأول إلى تنزيل الاعتمادات وأوزان النماذج. بعد ذلك تستخدم معالجة المستندات والتضمين والتوليد خدماتك المحلية المهيّأة.")}</div><div class="flow-list">{''.join(f'<div class="flow-row"><span class="flow-number">{n}</span><div>{h(en,ar,3)}{p(de,da)}</div></div>' for n,en,ar,de,da in [(1,"Collect","اجمع","Create a collection and add supported documents.","أنشئ مجموعة وأضف المستندات المدعومة."),(2,"Authorize","حدّد الصلاحيات","Keep it private or share through explicit collection access.","احتفظ بخصوصيتها أو شاركها بصلاحيات وصول صريحة."),(3,"Ask and inspect","اسأل وافحص","Retrieve evidence, generate an answer, then open its current source.","استرجع الدليل، وولّد الإجابة، ثم افتح مصدرها الحالي."),(4,"Repeat deliberately","كرّر بوضوح","Save explicit knowledge steps in a bounded workflow.","احفظ خطوات معرفة صريحة في مسار محدود المهام.")])}</div></div></section>
<section id="status" class="section"><div class="wrap"><div class="section-heading">{bi("LOCAL SERVICES", "الخدمات المحلية", "div", 'class="eyebrow"')}{h("What each service needs", "ما تحتاجه كل خدمة")}{p("Check the status of each service in the dashboard. A running application can still need a model download or a local tool.", "راجع حالة كل خدمة في لوحة التحكم. قد يحتاج التطبيق بعد تشغيله إلى تنزيل نموذج أو تثبيت أداة محلية.")}{note}</div>
{p("Use .NET SDK 11.0.101, PostgreSQL 18.7, Python 3.11+, Node.js 24 and npm. Run Qwen3.5-4B Q4_K_M for generation and Qwen3-Embedding-0.6B Q8_0 for semantic search through llama.cpp. Allow about 3.38 GB for the weights alone.", "جهّز ‎.NET SDK 11.0.101 وPostgreSQL 18.7 وPython 3.11 أو أحدث وNode.js 24 مع npm. شغّل Qwen3.5-4B Q4_K_M للتوليد وQwen3-Embedding-0.6B Q8_0 للبحث الدلالي عبر llama.cpp. تحتاج الأوزان وحدها إلى نحو 3.38 غيغابايت.")}
<a href="docs/models.html">{t("Model setup and licenses","إعداد النماذج وتراخيصها")}</a>
{table([("Area","المجال"),("Status","الحالة"),("Details","التفاصيل")],states)}</div></section>
<section class="section"><div class="wrap closing">{h("Start with the operating boundaries", "ابدأ بفهم حدود التشغيل")}{p("Learn how to set up your library, choose who can read each collection and check the limits of local models.", "تعلّم إعداد المكتبة وتحديد من يمكنه قراءة كل مجموعة ومراجعة حدود النماذج المحلية.")}<div class="actions"><a class="btn btn-primary" href="docs/quickstart.html">{bi("Open the documentation", "افتح التوثيق")}</a><a class="btn" href="docs/validation.html">{bi("Read validation limits", "اقرأ حدود التحقق")}</a></div></div></section></main>'''


if __name__ == "__main__":
    main()
