"""Paired, static Ghayl AI sample scenarios and local setup walkthrough."""
from hashlib import sha256
from html import escape
from pathlib import Path

ASSETS = Path(__file__).resolve().parents[1] / "assets" / "experience"


def render_experiences(lang, t, layout, write, release, arrow):
    """Use the site shell, release gate, local search, and shared copy controls."""
    other = "ar" if lang == "en" else "en"
    docs = f"../../docs/{lang}/"

    def asset(name):
        content = (ASSETS / name).read_bytes().replace(b"\r\n", b"\n")
        digest = sha256(content).hexdigest()[:10]
        return f"../../assets/experience/{name}?v={digest}"

    resources = (f'<link rel="stylesheet" href="{asset("walk.css")}"/>'
                 f'<script defer src="{asset("walk.js")}"></script>')

    def page(slug, label, title, intro, scenes, next_label, next_url, topic):
        links, panels = [], []
        start = slug == "start"
        for number, (name, short, heading, body) in enumerate(scenes, 1):
            links.append(f'<a href="#{name}"><bdi dir="ltr">{number:02}</bdi>{short}</a>')
            panels.append(f'<article id="{name}" class="walk-panel" tabindex="-1">'
                          f'<h2>{heading}</h2>\n{body}</article>')
        play = ""
        if start and len(scenes) == 5:
            play = f'''<button type="button" hidden class="walk-play" data-stop="{t('Stop overview','إيقاف العرض')}"
                data-play="{t('Play 60-second overview','شاهد الشرح في دقيقة')}">
                <span>{t("Play 60-second overview","شاهد الشرح في دقيقة")}</span>
                <progress max="60" value="0" aria-label="{t('Elapsed seconds','الوقت المنقضي بالثواني')}"></progress>
            </button>'''
        flow = f'''<main class="walk wrap" id="main">
<div class="walk-intro">
  <div><div class="eyebrow"><i aria-hidden="true"></i>{label}</div>
  <h1>{title}</h1><p>{intro}</p></div>{play}
</div>
<div class="walk-stage">
  <nav aria-label="{label}" class="walk-nav">{"".join(links)}</nav>
  <div class="walk-pages">{"".join(panels)}
    <div class="walk-actions">
      <a class="btn btn-primary" data-finish href="{next_url}"><span>{next_label}</span>{arrow}</a>
      <a class="btn" href="{docs}{topic}/">{t("Full guide","الدليل الكامل")}</a>
    </div>
  </div>
</div>
</main>'''
        html = layout(title, flow, "../../", f"../../{other}/{slug}/", intro)
        write(f"{lang}/{slug}/index.html", html.replace("</head>", resources + "</head>", 1))

    passage = t("Keep records for seven years from the date the file is closed.",
                "تُحفظ السجلات لمدة سبع سنوات من تاريخ إغلاق الملف.")
    question = t("How long do we keep records, and when does that period start?",
                 "ما مدة الاحتفاظ بالسجلات، ومتى تبدأ؟")

    def example(answer, source, excerpt, prompt, options, correct, explanation):
        # All text, including the answer key, is readable when scripts are off.
        choices = "".join(
            f'<button type="button" aria-pressed="false" data-right="{int(i == correct)}">{choice}</button>'
            for i, choice in enumerate(options))
        return f'''<div class="walk-answer">
  <strong><img alt="" width="25" height="27" src="../../assets/ghayl-ai.svg"/>{t("Ask Ghayl","اسأل غيل")}</strong>
  <p>{answer}</p></div>
<details class="walk-proof"><summary>{source}</summary><blockquote>{excerpt}</blockquote></details>
<div class="walk-check">
  <h3>{prompt}</h3>
  <div hidden class="walk-options">{choices}</div>
  <p role="status" data-yes="{t("Correct.","إجابة صحيحة.")}" data-no="{t("Check the source again.","راجع المصدر مرة أخرى.")}"></p>
  <noscript><p>{explanation}</p></noscript>
  <p class="walk-reason" hidden>{explanation}</p>
</div>'''

    cases = [
        ("retention", t("Check a citation", "تحقّق من الاستشهاد"), question, example(
            t("Keep the records for seven years, starting on the day the file closes.",
              "تحتفظ بالسجلات سبع سنوات تبدأ يوم إغلاق الملف."),
            t("Open citation · Records retention policy · v1", "افتح الاستشهاد · سياسة الاحتفاظ بالسجلات · الإصدار الأول"),
            passage,
            t("A file opened in 2024 and closed in 2026. When does the clock start?",
              "فُتح ملف عام 2024 وأُغلق عام 2026. متى تبدأ مدة الاحتفاظ؟"),
            ["2024", "2026"], 1,
            t("The policy uses the closing date, so the seven years start in 2026.",
              "تُحسب السنوات السبع من تاريخ الإغلاق، أي من عام 2026."))),
        ("approval", t("Test a missing detail", "اختبر غياب المعلومة"),
         t("Who approves the disposal of records?", "من يوافق على إتلاف السجلات؟"), example(
            t("I can’t identify an approver. The available document only states how long to keep records.",
              "لا أستطيع تحديد صاحب صلاحية الموافقة. تذكر الوثيقة المتاحة مدة الاحتفاظ فقط."),
            t("Inspect the available document · v1", "راجع نص الوثيقة المتاحة · الإصدار الأول"), passage,
            t("Does this policy authorize the archive manager to approve disposal?",
              "هل تمنح هذه السياسة مدير الأرشيف صلاحية الموافقة على الإتلاف؟"),
            [t("Yes", "نعم"), t("No evidence", "لا يوجد دليل")], 1,
            t("Ask the policy owner for the disposal procedure before assigning responsibility.",
              "اطلب من مالك السياسة إجراء الإتلاف المعتمد قبل تحديد المسؤول."))),
        ("revision", t("Compare versions", "قارن إصدارين"),
         t("An amended policy replaced v1. Which rule applies now?", "حلّ إصدار جديد محل السياسة السابقة. ما المدة المعتمدة الآن؟"), example(
            t("The current version requires eight years from the day the file closes.",
              "تُلزم النسخة الحالية بحفظ السجلات ثماني سنوات من يوم إغلاق الملف."),
            t("Open citation · Records retention policy · v2", "افتح الاستشهاد · سياسة الاحتفاظ بالسجلات · الإصدار الثاني"),
            t("Keep records for eight years from the date the file is closed. This revision replaces version 1.",
              "تُحفظ السجلات ثماني سنوات من تاريخ إغلاق الملف. تحلّ هذه النسخة محل الإصدار الأول."),
            t("Which version supports this answer?", "أي إصدار يدعم هذه الإجابة؟"),
            [t("Version 2", "الإصدار الثاني"), t("Version 1", "الإصدار الأول")], 0,
            t("The old answer depends on v1. Ask again after the source changes and check the new citation.",
              "استندت الإجابة السابقة إلى الإصدار الأول. أعد طرح السؤال بعد تعديل المصدر وراجع الاستشهاد الجديد."))),
        ("minutes", t("Review a transcript", "راجع تفريغ اجتماع"),
         t("What did the team agree to deliver on Thursday?", "ما الذي اتفق الفريق على تسليمه يوم الخميس؟"), example(
            t("The team agreed to send the draft archive inventory.", "اتفق الفريق على إرسال مسوّدة جرد الأرشيف."),
            t("Read the transcript · Team meeting · 01:14", "اقرأ التفريغ · اجتماع الفريق · 01:14"),
            t("01:14 — We’ll send the draft inventory on Thursday. The final version still needs review.",
              "01:14 — سنرسل مسوّدة الجرد يوم الخميس. النسخة النهائية لا تزال بحاجة إلى مراجعة."),
            t("Which file should you expect?", "أي ملف تتوقّع استلامه؟"),
            [t("Draft", "المسوّدة"), t("Final copy", "النسخة النهائية")], 0,
            t("The speaker promised a draft. In your workspace, compare key details with the original audio.",
              "وعد المتحدث بمسوّدة. عند استخدام التطبيق قارن التفاصيل المهمة بالتسجيل الأصلي.")))
    ]
    page("demo", t("INTERACTIVE DEMO", "تجربة تفاعلية"),
         t("Can you verify the answer?", "هل تؤيد الوثيقة الإجابة؟"),
         t("Choose a question, open its source and test your reading. These examples use fictional documents and scripted answers. No live model runs here.",
           "اختر سؤالًا وافتح المصدر ثم اختبر فهمك. تحاكي الأمثلة إجابات معدّة مسبقًا عن وثائق افتراضية دون تشغيل نموذج ذكاء اصطناعي."),
         cases, t("Run Ghayl AI locally", "شغّل غيل محليًا"), "../start/", "knowledge")

    def code(sample):
        return (f'<div class="code-block"><pre tabindex="0" dir="ltr"><code>{escape(sample)}</code></pre>'
                f'<button class="copy-code" type="button" aria-live="polite" hidden>{t("Copy code","نسخ الأمر")}</button></div>')

    def p(en, ar):
        return f'<p>{t(en, ar)}</p>'

    # Commands below are the native profile documented for 1.0.0 only.
    if not release or release[0] != "1.0.0" or "native" not in release[2]:
        page("start", t("LOCAL SETUP", "التشغيل المحلي"), t("Setup guide", "دليل التشغيل"),
             t("Follow the current handbook for installation details.", "راجع دليل التشغيل لمعرفة متطلبات النسخة الحالية."),
             [("guide", t("Handbook", "التوثيق"), t("Local quickstart", "دليل البدء"), "")],
             t("Try the demo", "جرّب غيل"), "../demo/", "quickstart")
        return

    download = "https://github.com/GhaylStack/ghayl-ai/releases/download/v1.0.0/"
    server = "https://github.com/ggml-org/llama.cpp/releases/tag/b12977"
    steps = [
        ("host", t("Prerequisites", "المتطلبات"), t("Check the host", "تحقّق من بيئة التشغيل"),
         p("Use Linux x86-64 with Bash in a private writable directory. Check the installed versions.",
           "استخدم بيئة لينكس بمعمارية x86-64 مع Bash ومجلد خاص قابل للكتابة. تحقّق من الإصدارات المثبّتة.")
         + '<ul class="walk-reqs" dir="ltr"><li>.NET SDK 11.0.101</li><li>PostgreSQL 18.7</li>'
         + '<li>Python 3.11+</li><li>Node.js 24 + npm</li></ul>'
         + p(f'Install a compatible <a href="{server}">llama.cpp server</a>. The tested build was b12977. Keep its libraries together. The two model files need about 3.38 GB of disk space, plus space for dependencies.',
             f'ثبّت خادم <a href="{server}">llama.cpp</a> المتوافق مع جهازك. استُخدم الإصدار b12977 في الاختبار. احتفظ بمكتباته معًا. يحتاج ملفّا النموذجين إلى نحو 3.38 غيغابايت من مساحة القرص إضافةً إلى مساحة التبعيات.')
         + code("dotnet --version\npsql --version\npython3 --version\nnode --version\nnpm --version")),
        ("package", t("Source package", "حزمة المصدر"), t("Verify the download", "تحقّق من سلامة الحزمة"),
         p("Save both files in the same directory. Open a terminal there. Continue only if the checksum passes.",
           "احفظ الملفّين في مجلد واحد وافتح الطرفية فيه. لا تنتقل إلى الخطوة التالية إلا إذا تطابقت البصمة.")
         + f'<div class="actions"><a class="btn" href="{download}ghayl-ai-1.0.0.tar.gz">{t("Source package ↓","حزمة المصدر ↓")}</a>'
         + f'<a class="btn" href="{download}SHA256SUMS">SHA256SUMS ↓</a></div>'
         + code("sha256sum -c SHA256SUMS")
         + p("For a Git checkout of v1.0.0, skip extraction and run the preparation script from the repository root.",
             "إذا نزّلت الإصدار v1.0.0 عبر Git فتجاوز فكّ الضغط وشغّل أمر الإعداد من جذر المستودع.")),
        ("models", t("Local models", "النماذج المحلية"), t("Prepare the two models", "جهّز النموذجين"),
         p("After verifying the archive, extract it and prepare the text-only profile. Run the next steps in this same shell.",
           "بعد التحقق من الحزمة، فكّ الضغط وجهّز بيئة النصوص. أكمل الخطوات في الطرفية نفسها.")
         + code("tar -xzf ghayl-ai-1.0.0.tar.gz && cd ghayl-ai-1.0.0")
         + code("python3 scripts/prepare-local.py --skip-media")
         + p("Preparation needs internet access for the first download unless files are staged locally. It verifies the weights and creates <code>deploy/local/.env</code>. Keep this file private.",
             "يتطلب التنزيل الأول اتصالًا بالإنترنت ما لم تكن الملفات متاحة محليًا. يتحقّق أمر الإعداد من أوزان النموذجين وينشئ ملف <code>deploy/local/.env</code>. احتفظ به سرّيًا.")),
        ("launch", t("Launch", "التشغيل"), t("Connect a fresh database", "اربط قاعدة بيانات جديدة"),
         p("Create a separate PostgreSQL database and an owner account with permission to create schemas. Enter its private Npgsql connection string at the terminal prompt. Keep this development server on loopback.",
           "أنشئ قاعدة PostgreSQL منفصلة وحساب مالك يملك صلاحية إنشاء المخططات. أدخل سلسلة اتصال Npgsql الخاصة في الطرفية. اقتصر على التشغيل المحلي في بيئة التطوير.")
         + code("read -rs -p 'DatabaseOptions__ConnectionString: ' DatabaseOptions__ConnectionString\necho\nexport DatabaseOptions__ConnectionString")
         + p("Replace the example server path with the absolute path on your machine before running this command.",
             "استبدل المسار في المثال بالمسار الكامل لخادم النموذج على جهازك قبل تنفيذ الأمر.")
         + code("python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server")
         + p("Open <bdi>http://localhost:5174</bdi> and sign in to tenant <code>root</code> as <code>admin@root.com</code> with <code>DEMO_PASSWORD</code> from the private file. Change it immediately.",
             "افتح <bdi>http://localhost:5174</bdi> وادخل إلى المستأجر <code>root</code> بحساب <code>admin@root.com</code> وكلمة مرور <code>DEMO_PASSWORD</code> من الملف الخاص، ثم غيّرها فورًا.")),
        ("answer", t("First answer", "الإجابة الأولى"), t("Check the cited passage", "راجع المقطع المستشهد به"),
         p("Check Model & services. In the knowledge library, create a private collection, then save the following text as a document titled “Records retention policy”.",
           "تحقّق من حالة النموذج والخدمات. في مكتبة المعرفة، أنشئ مجموعة خاصة واحفظ النص التالي في وثيقة بعنوان «سياسة الاحتفاظ بالسجلات».")
         + code(passage).replace('dir="ltr"', 'dir="auto"')
         + p("In Ask Ghayl, choose the collection and ask the following question.",
             "في «اسأل غيل»، اختر المجموعة واطرح السؤال التالي.")
         + code(question).replace('dir="ltr"', 'dir="auto"')
         + p("Open the citation. Confirm the version, the seven-year period and the file closure date that starts it.",
             "افتح الاستشهاد وتحقّق من الإصدار ومن أن مدة السنوات السبع تبدأ بتاريخ إغلاق الملف."))
    ]
    page("start", t("LOCAL SETUP · v1.0.0", "التشغيل المحلي · الإصدار 1.0.0"),
         t("Run Ghayl AI locally", "شغّل غيل على جهازك"),
         t("Follow five steps from the Linux source package to a cited answer. The overview takes one minute. Installation time depends on your machine and connection.",
           "خمس خطوات من حزمة لينكس إلى إجابة موثّقة. يستغرق الشرح دقيقة، وتختلف مدة التثبيت بحسب جهازك واتصالك."),
         steps, t("Try the demo", "جرّب غيل"), "../demo/", "quickstart")
