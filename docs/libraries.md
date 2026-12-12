# المكتبات وأدوارها · Libraries and roles

> **[Ghayl AI v1.0.0](release-scope.md)** · [تقنيات الإصدار وأدوارها](https://ghaylstack.github.io/ghayl-ai/ar/#technology) · [Current components and roles](https://ghaylstack.github.io/ghayl-ai/en/#technology)
>
> يصف الجرد أدناه نسخة سابقة. راجع تقرير الإصدار أعلاه لمعرفة نتائج التحقق اللاحقة وإعداد التشغيل المعتمد.
> This inventory records an earlier development snapshot. The release report above covers subsequent acceptance results and the tested configuration.

هذا جرد **للملفات الفعلية في نسخة غيل AI المستعادة في 5 ديسمبر 2026**. يعرض نسخة كل تثبيت مركزي في .NET، والنسخة المحلولة لكل تبعية مباشرة في واجهتَي Dashboard وAdmin. لا تعني كلمة «موجودة» أن المكتبة تدخل كل عملية تشغيل أو أن كل مسار موروث جرى اختباره.

المراجع الحاكمة: [تثبيتات NuGet](../src/Directory.Packages.props)، [SDK](../global.json)، [Dashboard](../clients/dashboard/package.json) و[قفل Dashboard](../clients/dashboard/package-lock.json)، [Admin](../clients/admin/package.json) و[قفل Admin](../clients/admin/package-lock.json). نتائج التشغيل منفصلة في [التحقق](validation.md).

## المكونات التي تقدم تجربة المعرفة

| المكوّن | دوره في غيل AI | حدود الوصف |
| --- | --- | --- |
| .NET / ASP.NET Core 11 | تشغيل API، تسجيل الدخول والصلاحيات والخدمات المؤسسية | SDK المثبت في global.json هو 11.0.100؛ نتيجة البناء تسجل مستقلة. |
| EF Core + Npgsql | حفظ المجموعات والمستندات والإصدارات والمحادثات، وتعريفات Automation وسجلها في PostgreSQL | عزل المؤسسة والصلاحية يطبقه التطبيق؛ التحقق المدمج من هجرات Automation وواجهاتها ما زال معلقًا. |
| Microsoft.Extensions.AI.Abstractions | عقد موحد لاستدعاء نموذج محلي عبر IChatClient | لا يجلب نموذجًا ولا يفرض اشتراك API. |
| PdfPig | استخراج النص المضمّن في PDF ومواضع الصفحات، وتمييز الصفحات التي تحتاج OCR | تبقى طبقة النص الموجودة كما هي؛ تستخدم الصفحات المصورة مسار Tesseract/Poppler الاختياري. |
| Tesseract + tessdata_fast | قراءة النص العربي والإنجليزي المطبوع من الصور وصفحات PDF الممسوحة | يتطلب أداة وملفات لغة محلية؛ لا يضمن دقة الحروف أو بنية الجداول أو الخط اليدوي. |
| Poppler / pdftoppm | تحويل صفحة PDF ممسوحة إلى صورة محدودة قبل OCR | CLI مستقل؛ ترخيصه وإشعارات حزمة النظام منفصلة عن ترخيص .NET. |
| whisper.cpp + Whisper base | تفريغ تسجيل مرفوع محليًا إلى نص وتوقيت مقاطع، ثم حفظه كمستند معرفة | قيس خطأ الكلمات العربي على ثلاث عينات كلام مقروء؛ هذا لا يثبت دقة الاجتماعات أو تكامل HTTP. |
| FFmpeg | تحويل صيغ التسجيل إلى WAV عند توفره | اختياري؛ بدونه يلزم WAV بالمواصفات المحددة، وترخيصه يعتمد على البناء المثبت. |
| وحدة Automation في غيل AI | تدفقات معرفة يدوية مرتبة وموصل مجلدات محلية معتمدة | شيفرة تطبيق تستخدم خدمات Knowledge عبر DI؛ لا تضيف محرك وكلاء خارجيًا أو جدولة أو تنفيذ سكربتات عامة. |
| مستخرج DOCX في Knowledge | قراءة نص المستند من حاوية DOCX المحدودة | يعتمد على أدوات ZIP/XML في .NET؛ لا يحوّل الصور إلى نص. |
| React + TypeScript + Vite | واجهة المساعد والمكتبة وسجل المحادثة وبناء ملفات الويب | الواجهة تتصل بـAPI؛ اختبارات المحاكاة تختلف عن تشغيل الخدمات الفعلية. |
| Tailwind + Radix + Lucide | التنسيق والحوارات واتجاه الواجهة والأيقونات | تدعم تجربة العربية والإنجليزية؛ ليست محرك ذكاء اصطناعي. |
| i18next + react-i18next | ترجمة عناصر الواجهة وتبديل اللغة | ترجمة الواجهة لا تثبت جودة إجابات النموذج بالعربية. |
| llama.cpp | تنفيذ نموذج اللغة على جهاز/خادم المؤسسة | الملف التنفيذي المختار بُني لـLinux x86_64؛ لا نزعم فحص كل منصة. |
| Qwen3.5-4B Q4_K_M | مرشح التوليد المحلي الحالي، بملف GGUF منشور بواسطة Unsloth وميزانية تفكير 128 token | خضع لتجارب معزولة؛ لم يكتمل قبوله داخل التطبيق، ولا تثبت صحة JSON دقة المحتوى. |
| Qwen3-Embedding-0.6B Q8_0 | مرشح الاسترجاع الحالي: 1024 بُعدًا وتجميع LAST وحد 2048 token | يضيف تعليمات للسؤال دون بادئة للمقاطع؛ نتيجة الترتيب المستقل منفصلة عن تحقق API. |
| multilingual E5-base / E5-small | ملف E5 باقٍ للتوافق وخطوط الأساس التاريخية | بادئتا query:/passage: وحد 512 token؛ ليس هو النموذج المضبوط في إعداد التطوير الحالي. |

## مكونات التشغيل خارج npm وNuGet

| المكوّن | النسخة أو المرجع المحدد | الدور | مصدر الاختيار |
| --- | --- | --- | --- |
| PostgreSQL | 18.7 | قاعدة بيانات المعاينة | [التشغيل المحلي](../deploy/local/compose.yml) |
| llama.cpp | b12977؛ الشيفرة 1579b02545274244eb159d204218d8dfab37baf0 | خادم توليد محلي بواجهة HTTP | [Dockerfile المثبت والبصمة](../deploy/local/llama.Dockerfile) |
| Qwen3.5-4B | مرجع الأصل Qwen بالمراجعة 851bf6e806efd8d0a36b00ddf55e13ccb7b8cd0a؛ ملف Unsloth GGUF Q4_K_M بالمراجعة e87f176479d0855a907a41277aca2f8ee7a09523 | مرشح التطوير للتوليد؛ 2,740,937,888 بايت؛ سياق 8192 token وتفكير محدود بـ128 | [بيانات الملف الحالي](../validation/generation-model-metadata.json) و[ترخيص الأصل](../licenses/models/qwen3.5-4b/LICENSE) |
| Qwen3-Embedding-0.6B | بطاقة الأصل المفحوصة عند 97b0c614be4d77ee51c0cef4e5f07c00f9eb65b3؛ ملف GGUF الرسمي Q8_0 بالمراجعة 370f27d7550e0def9b39c1f16d3fbaa13aa67728 | مرشح التطوير للاسترجاع؛ 639,150,592 بايت؛ 1024 بُعدًا وLAST | [بيانات الملف الحالي](../validation/embedding-model-metadata.json) و[مصدر تصريح Apache-2.0](../licenses/models/qwen3-embedding-0.6b/README.md) |
| Qwen3-4B-Instruct-2507 | الأصل Qwen بالمراجعة cdbee75f17c01a7cc42f958dc650907174af0554؛ ملف Unsloth GGUF Q4_K_M بالمراجعة a06e946bb6b655725eafa393f4a9745d460374c9 | خط أساس تاريخي؛ 2,497,281,120 بايت؛ non-thinking وسياق 8192 token | [بيانات خط الأساس](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-model-qwen3-4b-baseline-metadata.json) و[ترخيص الأصل](../licenses/models/Qwen3-4B-Instruct-2507/LICENSE) |
| multilingual E5-base | الأصل intfloat بالمراجعة d128750597153bb5987e10b1c3493a34e5a4502a؛ ملف keisuke-miyako GGUF Q8_0 بالمراجعة f9d31a534c1f17dd08be3b13a14f358610ad1de5 | خط أساس تاريخي؛ 303,138,656 بايت؛ 768 بُعدًا وmean pooling | [بيانات خط الأساس](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/embedding-model-e5-base-baseline-metadata.json) و[مصدر تصريح الترخيص](../licenses/models/multilingual-e5-base/README.md) |
| Tesseract | 5.5.0 في اختبار OCR المسجل؛ نسخة حزمة التشغيل يحددها التوزيع | OCR محلي بالعربية والإنجليزية؛ Apache-2.0 | [السلوك والاختبار والمصادر](features/ocr.md) |
| tessdata_fast | مراجعة 87416418657359cb625c412a48b6e1d6d41c29bd؛ ملفا ara وeng مثبتان بالبصمة | بيانات اللغة؛ Apache-2.0 | [بصمات ملفات اللغة](features/ocr.md#pinned-language-files-used-for-validation) |
| Poppler / pdftoppm | 26.05.0 في اختبار OCR المسجل؛ نسخة حزمة التشغيل يحددها التوزيع | تحويل صفحات PDF قبل OCR؛ مكوّن GPL منفصل | [توثيق OCR](features/ocr.md) و[المصدر الرسمي](https://poppler.freedesktop.org/) |
| whisper.cpp | v1.9.6؛ الالتزام 96ec4d9823e9d0211944172da35f9f29134af990 | CLI للتفريغ المحلي؛ بني من المصدر المثبت، ونتيجة inference تسجل منفصلة | [بيانات الأداة](../validation/meeting-model-metadata.json) و[MIT المحفوظ](../licenses/runtime/whisper.cpp/LICENSE) |
| Whisper base متعدد اللغات | ggml-base.bin؛ مراجعة التحويل 5359861c739e955e79d9a303bcbc70fb988958b1؛ 147,951,465 بايت | أوزان التفريغ؛ ترخيص الأصل MIT، وتنزيل التحويل مثبت بالبصمة | [بيانات الملف](../validation/meeting-model-metadata.json) و[ترخيص الأصل](../licenses/models/whisper-base/LICENSE) |
| FFmpeg | حزمة محلية اختيارية؛ لا يثبت هذا الجرد نسخة موحدة لكل جهاز | تحويل الصوت؛ ترخيص LGPL/GPL بحسب البناء الفعلي | [شرح الترخيص الرسمي](https://ffmpeg.org/legal.html) و[الصيغ والحدود](features/meetings.md) |
| Tajawal | ملفات الخط الموردة، مع إشعار OFL | الخط العربي للواجهات | [نص الترخيص](../licenses/Tajawal-OFL.txt) |

بصمة SHA-256 لمرشح التوليد Qwen3.5 الحالي: `00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4`. وبصمة مرشح المتجهات Qwen3 الحالي: `06507c7b42688469c4e7298b0a1e16deff06caf291cf0a5b278c308249c3e439`. تثبيت البصمة يثبت هوية الملف، ولا يقيس صحة الإجابات أو تكامل التطبيق.

تبقى بصمة Qwen3-4B-Instruct-2507 السابقة `3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597` وبصمة E5-base السابقة `dc1414a859deff8e3bdd22f70e5f81b2fad7566605f0107d35574408720bc104` محفوظتين في ملفي خط الأساس المرتبطين أعلاه. لا تُستعملان للتحقق من ملفات الإعداد الحالي.

يضبط التشغيل ملف `Qwen3`، ويكوّن السؤال بهذه التعليمات الإنجليزية، مع نص السؤال بعدها:

```text
Instruct: Given a web search query, retrieve relevant passages that answer the query
Query: {question}
```

يُرسل عنوان المصدر ونص المقطع دون بادئة E5. يتحقق العميل من EOS ذي المعرّف 151643 ويحتفظ به في نهاية كل نافذة، ويطبّع المتجه باستخدام L2؛ يضبط الخادم LAST pooling. يشمل حد 2048 token التعليمات وEOS. يضبط التشغيل المحلي وCompose سعة خادم llama.cpp على 2049 قبل المحاذاة الداخلية، حتى يبقى رمز واحد متاحًا بعد نافذة الإدخال. درجة الصفر الدنيا إعداد للترتيب فقط؛ لا تُنقل عتبة E5 السابقة 0.72، ولا تعني أي درجة هنا ثقة معايرة بالإجابة. تظل قيود المؤسسة والصلاحية والنسخة سابقة على استعمال النص أو المتجهات. الحفظ المؤقت محدود ويشمل هوية ملف المتجهات وتعليماته وأبعاده وحدوده، ولا يُنشأ فهرس pgvector دائم. يحتفظ المحول بملف E5 وبادئتي `query: ` و`passage: ` وحده البالغ 512 token.

في [إعادة التشغيل المستقلة لمرشح Qwen3](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/qwen3-embedding-candidate-replay.json)، بلغ وجود الدليل ضمن أول خمس نتائج 40/40 بالدلالي والهجين، ومنها 4/4 أسئلة عربية عن دليل إنجليزي. شمل القياس 19 مستندًا حاليًا و79 مقطعًا و50 سؤالًا؛ اجتاز 129 مدخلًا فحوص المتجهات والرموز، وكان أطولها 101 token. هذه ليست تجربة API أو حدود صلاحيات حية أو اختبار نوافذ طويلة أو جودة توليد. في [خط أساس E5-base](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-e5-base-comparison.json) كانت النتيجة 37/40 و1/4 عبر اللغتين؛ وبقي اللفظي 26/40 في المقارنتين. يبقى الوضع الدلالي مضبوطًا، دون تعميم هذه المجموعة الاصطناعية على دقة الاستخدام الواقعي.

احتفظت تقارير التقييم بخط أساس Qwen 1.7B وE5-small منفصلًا؛ [بيانات E5-small السابقة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/embedding-model-small-baseline-metadata.json) توثق ملف 384 بُعدًا بحجم 132,440,544 بايت. لا تستخدم هذه النسخ السابقة لوصف إعداد التشغيل الحالي.

يوثق [تقرير Qwen3.5 المعزول](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/qwen35-candidate-probe.json) تجارب العقد والمحتوى والموارد. صحح التفكير المحدود بـ128 token خطأ مقارنة عددية في سؤال واحد خلال نحو 58 ثانية؛ هذه ليست نسبة دقة شاملة أو ضمانًا لزمن API. لم يُضمّن المساعد الحسابي التشخيصي في التطبيق. الإعداد الحالي **مرشح تطوير، وقبوله المتكامل ما زال معلقًا**.

خط أساس Qwen3-4B-Instruct-2507 التاريخي، `20261205T084548-72047c`، أعاد 21 استجابة API و29 خطأ من 50 محاولة. خروج SIGKILL ثابت لكن سببه غير مؤكد. مراجعة الوكيل لأول 40 سؤالًا قابلًا للإجابة منحت 16/40 نجاحًا صارمًا، وهذه ليست نتيجة استرجاع أو شهادة بشرية أو تقييمًا لمرشح Qwen3.5 الحالي. [التشغيل المحفوظ](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-runtime-qwen4b-q8-failure.json) و[تشخيص الموارد](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/model-resource-review-qwen4b-q8.json) و[مراجعتا المحتوى](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/content-review-qwen4b-first20.json) [Q021–Q040](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/content-review-qwen4b-last20.json).

ميزة [OCR](features/ocr.md) لا تضيف NuGet جديدًا؛ تستخدم أدوات محلية بإدخال ومخرجات ومهل محدودة، وتحفظ وسم OCR ورقم الصفحة. تضيف [الاجتماعات](features/meetings.md) نموذجًا وأداة محلية وتحويل FFmpeg اختياريًا، وتحفظ النص والتوقيت دون الصوت الأصلي. تستخدم [Automation](features/automation.md) بنية EF/Knowledge الموجودة لتدفقات يدوية وموصلات مجلدات مسماة؛ لا يمثل وجود Hangfire في الأساس جدولة لهذه التدفقات. يسمح استبدال النص/الملف بـ`expectedVersion` اختياري، ويرفض النسخة القديمة قبل التعديل وإبطال التاريخ.

حالة التحقق عند هذا checkpoint: نجحت مجموعة Knowledge المدمجة في 200/200 اختبار دون فشل أو اختبارات متخطاة، بينها ثلاث عينات OCR فعلية وفحصا تشغيل فعليان لمسار الاجتماعات. وللواجهة [تشغيل كامل واحد نجح فيه 21/21](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/frontend-combined-validation.json)، دون فشل أو اختبارات متخطاة، مع نجاح TypeScript/Vite وESLint وصفر أخطاء و12 تحذيرًا سابقًا. تستخدم حالات المتصفح API محاكى. لم يكتمل قبول المرشح داخل التطبيق؛ تُسجّل بقية نتائج Automation والمضيف والترحيل وواجهات الميزات والمتصفح الحي في [التحقق](validation.md). صفحة المنتج مسودة خاصة غير منشورة.

سجّل Whisper base نسبة خطأ كلمات مطبّعة 42.03% (29 تعديلًا على 69 كلمة مرجعية) في ثلاث عينات عربية ثابتة من FLEURS. يوضح [التقرير](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-runtime-validation.json) إعداد اللغة والتطبيع ونطاق CLI؛ لا يقيس اجتماعات طويلة أو دقة اللهجات أو تكامل HTTP. يبقى base هو الإعداد المرفق، وتبقى [مقارنة small المنفصلة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-small-candidate-metadata.json) خارج قرار تغيير الافتراضي في هذا checkpoint.

## جميع تثبيتات .NET المركزية

¹ **تثبيت مركزي فقط**: لا يوجد PackageReference مباشر بالاسم في مشاريع/ملفات props الممسوحة؛ قد يكون اعتمادًا انتقاليًا أو تثبيتًا احتياطيًا. يحتاج تحديد دخوله الفعلي لكل تطبيق قراءة project.assets.json الناتج عن restore.

² **مرجع مصدر مباشر**: يوجد في مشروع واحد على الأقل من الشجرة. قد يكون في أساس موروث أو أداة أو مسار اختياري، ولا يعني أنه جزء من Knowledge أو أنه نشط في المعاينة.

عدد التثبيتات المركزية: **166**. نسخة الجرد تطابق الملف ذي SHA-256 `0a854972c00529ff8ba25012eec94b08cc8b54bdfe397a82ae31323a64c57234`. هذه قائمة تثبيتات وليست SBOM كاملًا لكل اعتماد انتقالي وصورة حاوية.

| المكتبة | النسخة المركزية | موضع الاستخدام | الدور |
| --- | --- | --- | --- |
| `Asp.Versioning.Http` | 10.2.3 | مرجع مصدر مباشر² | إصدارات نقاط HTTP وMinimal APIs مثل api/v1/knowledge. |
| `Asp.Versioning.Mvc` | 10.2.1 | تثبيت مركزي فقط¹ | إدارة إصدارات وحدات تحكم MVC الموروثة. |
| `Asp.Versioning.Mvc.ApiExplorer` | 10.2.1 | مرجع مصدر مباشر² | وصف واجهات API وإصداراتها لأدوات التوثيق. |
| `Aspire.Hosting.AppHost` | 17.0.1 | مرجع مصدر مباشر² | تعريف مضيف Aspire وربط خدمات التطوير ومواردها. |
| `Aspire.Hosting.Dotnet` | 17.0.1 | مرجع مصدر مباشر² | تشغيل مشاريع .NET وإدارتها ضمن Aspire. |
| `Aspire.Hosting.JavaScript` | 17.0.1 | مرجع مصدر مباشر² | تشغيل تطبيقات JavaScript وإدارتها ضمن Aspire. |
| `Aspire.Hosting.PostgreSQL` | 17.0.1 | مرجع مصدر مباشر² | تعريف مورد PostgreSQL واتصالاته في Aspire. |
| `Aspire.Hosting.Redis` | 17.0.1 | مرجع مصدر مباشر² | تعريف مورد بروتوكول Redis للتخزين المؤقت ضمن Aspire. |
| `AutoFixture` | 4.18.1 | اختبارات | توليد بيانات للكائنات المستخدمة في الاختبارات. |
| `AWSSDK.S3` | 4.1.4 | مرجع مصدر مباشر² | واجهة S3 للملفات الموروثة؛ لا تعني استخدام خدمة AWS مدفوعة محليًا. |
| `Castle.Core` | 5.2.1 | تثبيت مركزي فقط¹ | وكلاء ديناميكية تستخدمها أدوات الاختبار والبدائل. |
| `ClosedXML` | 0.105.1 | مرجع مصدر مباشر² | إنشاء وتصدير مصنفات Excel في التقارير الموروثة. |
| `coverlet.collector` | 10.1.1 | اختبارات | جمع تغطية الشيفرة أثناء الاختبارات؛ لا يعمل داخل خدمة المعرفة. |
| `Dapper` | 2.1.100 | تثبيت مركزي فقط¹ | عمليات SQL خفيفة تستعملها بعض الاعتمادات الموروثة. |
| `Dapper.AOT` | 1.1.0 | تثبيت مركزي فقط¹ | توليد ربط Dapper وقت البناء بدل الاعتماد على التوليد وقت التشغيل. |
| `Docker.DotNet.Enhanced` | 4.6.0 | تثبيت مركزي فقط¹ | عميل Docker تستخدمه أدوات إدارة الحاويات. |
| `Docker.DotNet.Enhanced.Handler.Abstractions` | 4.6.0 | تثبيت مركزي فقط¹ | عقود نقل اتصال عميل Docker. |
| `Docker.DotNet.Enhanced.LegacyHttp` | 4.6.0 | تثبيت مركزي فقط¹ | مسار نقل HTTP القديم لعميل Docker. |
| `Docker.DotNet.Enhanced.NativeHttp` | 4.6.0 | تثبيت مركزي فقط¹ | مسار نقل HTTP الأصلي لعميل Docker. |
| `Docker.DotNet.Enhanced.NPipe` | 4.6.0 | تثبيت مركزي فقط¹ | اتصال Docker عبر named pipes على Windows. |
| `Docker.DotNet.Enhanced.Unix` | 4.6.0 | تثبيت مركزي فقط¹ | اتصال Docker عبر Unix sockets. |
| `Docker.DotNet.Enhanced.X509` | 4.6.0 | تثبيت مركزي فقط¹ | مصادقة الشهادات لاتصالات Docker المهيأة لها. |
| `DocumentFormat.OpenXml` | 3.5.1 | تثبيت مركزي فقط¹ | قراءة/كتابة صيغ Office Open XML في شجرة التقارير. |
| `DocumentFormat.OpenXml.Framework` | 3.5.1 | تثبيت مركزي فقط¹ | البنية المشتركة لحزم Office Open XML. |
| `ExcelNumberFormat` | 1.2.0 | تثبيت مركزي فقط¹ | تنسيق الأرقام عند توليد مصنفات Excel. |
| `Fare` | 2.2.2 | تثبيت مركزي فقط¹ | توليد نصوص توافق تعبيرات منتظمة لبيانات الاختبار. |
| `Finbuckle.MultiTenant` | 10.2.0 | مرجع مصدر مباشر² | حل هوية المؤسسة وعزل سياقها. |
| `Finbuckle.MultiTenant.Abstractions` | 10.2.0 | مرجع مصدر مباشر² | عقود المؤسسة والسياق متعدد المؤسسات. |
| `Finbuckle.MultiTenant.AspNetCore` | 10.2.0 | مرجع مصدر مباشر² | ربط سياق المؤسسة بخط طلبات ASP.NET Core. |
| `FluentValidation` | 12.2.0 | مرجع مصدر مباشر² | قواعد التحقق من مدخلات الطلبات. |
| `FluentValidation.DependencyInjectionExtensions` | 12.2.0 | مرجع مصدر مباشر² | تسجيل مدققات الطلبات في حاوية حقن الاعتماد. |
| `Google.Protobuf` | 3.36.2 | تثبيت مركزي فقط¹ | تسلسل رسائل Protocol Buffers. |
| `Grpc.AspNetCore` | 2.85.0 | تثبيت مركزي فقط¹ | حزمة تكامل gRPC مع ASP.NET Core في شجرة الأدوات. |
| `Grpc.AspNetCore.Server` | 2.85.0 | تثبيت مركزي فقط¹ | تشغيل نقاط خادم gRPC. |
| `Grpc.AspNetCore.Server.ClientFactory` | 2.85.0 | تثبيت مركزي فقط¹ | إنشاء عملاء gRPC من سياق خادم ASP.NET. |
| `Grpc.Core.Api` | 2.85.0 | تثبيت مركزي فقط¹ | العقود المشتركة لاتصالات gRPC. |
| `Grpc.Net.Client` | 2.85.0 | تثبيت مركزي فقط¹ | عميل gRPC باستخدام شبكة .NET. |
| `Grpc.Net.ClientFactory` | 2.85.0 | تثبيت مركزي فقط¹ | تسجيل عملاء gRPC ضمن حقن الاعتماد. |
| `Grpc.Net.Common` | 2.85.0 | تثبيت مركزي فقط¹ | مكونات مشتركة لعملاء وخوادم gRPC في .NET. |
| `Grpc.Tools` | 2.86.0 | تثبيت مركزي فقط¹ | توليد الشيفرة من تعريفات protobuf وقت البناء. |
| `Hangfire` | 1.8.25 | مرجع مصدر مباشر² | حزمة تجميع لجدولة المهام الخلفية في الأساس المؤسسي. |
| `Hangfire.Core` | 1.8.25 | تثبيت مركزي فقط¹ | محرك تنفيذ وجدولة المهام الخلفية. |
| `Hangfire.InMemory` | 1.0.0 | اختبارات | مخزن Hangfire في الذاكرة لسيناريوهات التشغيل المهيأة له. |
| `Hangfire.MemoryStorage` | 1.8.1.2 | مرجع مصدر مباشر² | موفر ذاكرة بديل لسيناريوهات Hangfire الموروثة/الاختبارات. |
| `Hangfire.PostgreSql` | 1.21.1 | مرجع مصدر مباشر² | حفظ طوابير وحالة مهام Hangfire في PostgreSQL. |
| `Hex1b` | 0.176.0 | تثبيت مركزي فقط¹ | عناصر طرفية تفاعلية في شجرة أدوات التطوير. |
| `MailKit` | 5.0.0 | مرجع مصدر مباشر² | عميل SMTP للبريد؛ المعاينة تستخدم مستقبل بريد محليًا. |
| `Mediator.Abstractions` | 3.0.2 | مرجع مصدر مباشر² | عقود إرسال الأوامر والاستعلامات داخل التطبيق. |
| `Mediator.SourceGenerator` | 3.0.2 | مرجع مصدر مباشر² | توليد ربط معالجات الأوامر والاستعلامات وقت البناء. |
| `MessagePack` | 3.1.12 | تثبيت مركزي فقط¹ | تسلسل ثنائي مضغوط في شجرة المكونات الموروثة. |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 11.0.0 | مرجع مصدر مباشر² | التحقق من رموز دخول Bearer لواجهات API. |
| `Microsoft.AspNetCore.Authentication.OpenIdConnect` | 11.0.0 | تثبيت مركزي فقط¹ | دعم مصادقة OIDC للتكامل الموروث المهيأ له. |
| `Microsoft.AspNetCore.DataProtection.StackExchangeRedis` | 11.0.0 | مرجع مصدر مباشر² | مشاركة مفاتيح حماية بيانات ASP.NET عبر Redis عند تهيئته. |
| `Microsoft.AspNetCore.Identity` | 2.3.14 | تثبيت مركزي فقط¹ | مكون توافق قديم من منظومة Identity الموروثة؛ لا يمثل إصدار ASP.NET المضيف. |
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | 11.0.0 | مرجع مصدر مباشر² | تخزين حسابات وأدوار Identity عبر EF Core. |
| `Microsoft.AspNetCore.Mvc.Testing` | 11.0.0 | اختبارات | تشغيل مضيف ويب معزول لاختبارات API. |
| `Microsoft.AspNetCore.OpenApi` | 11.0.0 | مرجع مصدر مباشر² | إنتاج وصف OpenAPI من نقاط الخادم. |
| `Microsoft.AspNetCore.SignalR.Client` | 11.0.0 | اختبارات | عميل .NET للاتصالات الآنية والاختبارات/التكاملات. |
| `Microsoft.AspNetCore.SignalR.StackExchangeRedis` | 11.0.0 | مرجع مصدر مباشر² | تنسيق رسائل SignalR عبر مخزن Redis عند تهيئته. |
| `Microsoft.Bcl.AsyncInterfaces` | 11.0.0 | تثبيت مركزي فقط¹ | عقود التعداد والتخلص غير المتزامن للتوافق بين المكتبات. |
| `Microsoft.Bcl.Cryptography` | 11.0.0 | تثبيت مركزي فقط¹ | عقود وأدوات تشفير مساعدة بين إصدارات المكتبات. |
| `Microsoft.Build.Framework` | 18.12.2 | تثبيت مركزي فقط¹ | عقود MSBuild لمهام أدوات البناء. |
| `Microsoft.CodeAnalysis.Analyzers` | 5.12.0 | تثبيت مركزي فقط¹ | قواعد تحليل شيفرة Roslyn وقت البناء. |
| `Microsoft.CodeAnalysis.CSharp.Workspaces` | 5.12.0 | تثبيت مركزي فقط¹ | قراءة نماذج مشاريع C# لأدوات التصميم والتحليل. |
| `Microsoft.CodeAnalysis.Workspaces.MSBuild` | 5.12.0 | تثبيت مركزي فقط¹ | تحميل المشاريع بواسطة MSBuild في أدوات Roslyn. |
| `Microsoft.EntityFrameworkCore` | 11.0.0 | مرجع مصدر مباشر² | نمذجة البيانات والوصول إلى قواعدها عبر EF Core. |
| `Microsoft.EntityFrameworkCore.Abstractions` | 11.0.0 | مرجع مصدر مباشر² | عقود EF Core المشتركة. |
| `Microsoft.EntityFrameworkCore.Design` | 11.0.0 | مرجع مصدر مباشر² | أدوات إنشاء وترحيل مخططات EF وقت التطوير. |
| `Microsoft.EntityFrameworkCore.InMemory` | 11.0.0 | اختبارات | موفر بيانات في الذاكرة لاختبارات معزولة. |
| `Microsoft.EntityFrameworkCore.Relational` | 11.0.0 | مرجع مصدر مباشر² | خدمات EF الخاصة بالقواعد العلائقية والاستعلامات والمخططات. |
| `Microsoft.EntityFrameworkCore.Sqlite` | 11.0.0 | اختبارات | SQLite للاختبارات المعزولة؛ لا يثبت سلوك PostgreSQL. |
| `Microsoft.EntityFrameworkCore.SqlServer` | 11.0.0 | مرجع مصدر مباشر² | موفر SQL Server الموروث؛ ليس قاعدة معاينة غيل AI المحلية. |
| `Microsoft.Extensions.AI.Abstractions` | 11.0.1 | مرجع مصدر مباشر² | عقد IChatClient الذي يربط Knowledge بخادم النموذج المحلي. |
| `Microsoft.Extensions.Caching.Abstractions` | 11.0.0 | تثبيت مركزي فقط¹ | عقود التخزين المؤقت. |
| `Microsoft.Extensions.Caching.Hybrid` | 11.0.1 | مرجع مصدر مباشر² | تنسيق التخزين المؤقت المحلي والموزع عند تهيئته. |
| `Microsoft.Extensions.Caching.Memory` | 11.0.0 | مرجع مصدر مباشر² | تخزين مؤقت داخل عملية الخادم. |
| `Microsoft.Extensions.Caching.StackExchangeRedis` | 11.0.0 | مرجع مصدر مباشر² | تخزين مؤقت موزع عبر بروتوكول Redis. |
| `Microsoft.Extensions.Configuration` | 11.0.0 | مرجع مصدر مباشر² | قراءة وتجميع إعدادات التطبيق. |
| `Microsoft.Extensions.Configuration.Abstractions` | 11.0.0 | تثبيت مركزي فقط¹ | عقود مزودي الإعدادات. |
| `Microsoft.Extensions.Configuration.Binder` | 11.0.0 | مرجع مصدر مباشر² | ربط الإعدادات بالكائنات المعرّفة في الشيفرة. |
| `Microsoft.Extensions.DependencyInjection` | 11.0.0 | اختبارات | حاوية الخدمات وحقن الاعتماد. |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | 11.0.0 | تثبيت مركزي فقط¹ | عقود تسجيل الخدمات وطلبها. |
| `Microsoft.Extensions.Diagnostics` | 11.0.0 | تثبيت مركزي فقط¹ | بنية جمع وتشخيص قياسات التشغيل. |
| `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | 11.0.0 | مرجع مصدر مباشر² | فحوص صحة اتصال قواعد EF، ومنها db:knowledge. |
| `Microsoft.Extensions.Hosting.Abstractions` | 11.0.0 | تثبيت مركزي فقط¹ | عقود دورة حياة المضيف وبيئة التشغيل. |
| `Microsoft.Extensions.Http` | 11.0.0 | تثبيت مركزي فقط¹ | مصنع عملاء HttpClient وإدارة دورات اتصالاتهم. |
| `Microsoft.Extensions.Http.Resilience` | 11.0.1 | مرجع مصدر مباشر² | سياسات مهلة وإعادة محاولة ومرونة لعملاء HTTP المهيئين لها. |
| `Microsoft.Extensions.Identity.Core` | 11.0.0 | تثبيت مركزي فقط¹ | خدمات الهوية الأساسية وكلمات المرور والمستخدمين. |
| `Microsoft.Extensions.Identity.Stores` | 11.0.0 | محوّل مؤسسات موروث | عقود مخازن بيانات المستخدمين والأدوار. |
| `Microsoft.Extensions.Logging` | 11.0.0 | تثبيت مركزي فقط¹ | البنية الأساسية للسجلات وإدارة مزوديها. |
| `Microsoft.Extensions.Logging.Abstractions` | 11.0.0 | تثبيت مركزي فقط¹ | عقود تسجيل الأحداث للتطبيق والمكتبات. |
| `Microsoft.Extensions.Options` | 11.0.0 | تثبيت مركزي فقط¹ | كائنات الإعدادات المكتوبة مثل KnowledgeOptions. |
| `Microsoft.Extensions.Options.ConfigurationExtensions` | 11.0.0 | مرجع مصدر مباشر² | ربط كائنات Options بمصادر إعدادات المضيف. |
| `Microsoft.Extensions.Options.DataAnnotations` | 11.0.0 | مرجع مصدر مباشر² | التحقق من كائنات الإعدادات بسمات DataAnnotations. |
| `Microsoft.Extensions.ServiceDiscovery` | 11.0.1 | تثبيت مركزي فقط¹ | حل عناوين الخدمات في بيئة التشغيل المركبة. |
| `Microsoft.FeatureManagement.AspNetCore` | 4.8.0 | مرجع مصدر مباشر² | تفعيل خصائص التطبيق وفق إعدادات الخادم. |
| `Microsoft.IdentityModel.Protocols` | 8.25.0 | تثبيت مركزي فقط¹ | قراءة بيانات بروتوكولات الهوية وتحديثها. |
| `Microsoft.IdentityModel.Protocols.OpenIdConnect` | 8.25.0 | تثبيت مركزي فقط¹ | بيانات OIDC والمفاتيح المعلنة لخدمات الهوية. |
| `Microsoft.NET.Test.Sdk` | 18.12.0 | اختبارات | تكامل مشاريع الاختبار مع مشغّل dotnet test. |
| `Microsoft.OpenApi` | 3.11.1 | تثبيت مركزي فقط¹ | نموذج كائنات وقراءة/كتابة مواصفات OpenAPI. |
| `Microsoft.Playwright` | 1.65.2 | مرجع مصدر مباشر² | تحكم Chromium لتوليد PDF في وحدة التقارير الموروثة. |
| `MimeKit` | 5.0.0 | مرجع مصدر مباشر² | تمثيل رسائل MIME ومرفقات البريد وتحليلها. |
| `Mono.Cecil` | 0.11.6 | تثبيت مركزي فقط¹ | قراءة وتجهيز تجميعات .NET في شجرة أدوات البناء. |
| `Nerdbank.MessagePack` | 1.4.108 | تثبيت مركزي فقط¹ | تسلسل MessagePack لمكونات الأدوات التي تعتمد عليه. |
| `Nerdbank.Streams` | 2.14.416 | تثبيت مركزي فقط¹ | قنوات وتدفقات نقل تستعملها مكتبات الأدوات. |
| `NetArchTest.Rules` | 1.3.2 | اختبارات | اختبار قواعد الفصل بين طبقات ووحدات الشيفرة. |
| `Newtonsoft.Json` | 13.0.4 | مرجع مصدر مباشر² | تسلسل JSON في أجزاء الأساس الموروثة. |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 11.0.0 | مرجع مصدر مباشر² | موفر EF Core للاتصال بقاعدة PostgreSQL المحلية. |
| `Npgsql.OpenTelemetry` | 11.0.0 | مرجع مصدر مباشر² | تتبع اتصالات PostgreSQL عبر OpenTelemetry. |
| `NSubstitute` | 6.2.0 | اختبارات | بدائل محكومة للخدمات في الاختبارات. |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.21.0 | مرجع مصدر مباشر² | تصدير القياسات والتتبعات عبر OTLP عند تفعيل الوجهة. |
| `OpenTelemetry.Extensions.Hosting` | 1.21.0 | مرجع مصدر مباشر² | تسجيل دورة حياة OpenTelemetry داخل مضيف .NET. |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.21.0 | مرجع مصدر مباشر² | قياس طلبات خادم ASP.NET Core. |
| `OpenTelemetry.Instrumentation.Http` | 1.21.0 | مرجع مصدر مباشر² | قياس طلبات HTTP الصادرة. |
| `OpenTelemetry.Instrumentation.Runtime` | 1.21.0 | مرجع مصدر مباشر² | قياسات وقت تشغيل .NET مثل الذاكرة وجمع المهملات. |
| `PdfPig` | 0.1.16 | مرجع مصدر مباشر² | استخراج نص PDF والصفحات في Knowledge؛ لا يوفر OCR. |
| `Polly.Core` | 8.9.1 | تثبيت مركزي فقط¹ | تنفيذ سياسات مرونة الاستدعاءات. |
| `Polly.Extensions` | 8.9.1 | تثبيت مركزي فقط¹ | تسجيل وتهيئة سياسات Polly في المضيف. |
| `Polly.RateLimiting` | 8.9.1 | تثبيت مركزي فقط¹ | دمج محددات المعدل مع سياسات المرونة. |
| `PolyType` | 1.4.1 | تثبيت مركزي فقط¹ | وصف الأنواع لتوليد/تشغيل أدوات التسلسل. |
| `QRCoder` | 1.9.0 | تثبيت مركزي فقط¹ | توليد رموز QR في مكونات .NET الموروثة. |
| `RabbitMQ.Client` | 7.3.0 | مرجع مصدر مباشر² | عميل ناقل RabbitMQ الاختياري في الأساس الموروث. |
| `Scalar.AspNetCore` | 3.4.3 | مرجع مصدر مباشر² | عرض مرجع واجهات API التفاعلي. |
| `SendGrid` | 9.29.3 | مرجع مصدر مباشر² | موصل بريد سحابي موروث اختياري؛ غير مهيأ في المعاينة المحلية. |
| `Serilog` | 4.4.2 | مرجع مصدر مباشر² | السجلات المنظمة للخادم. |
| `Serilog.AspNetCore` | 11.0.1 | مرجع مصدر مباشر² | ربط Serilog بطلبات ومضيف ASP.NET Core. |
| `Serilog.Enrichers.CorrelationId` | 3.0.1 | مرجع مصدر مباشر² | ربط سجلات الطلب الواحد بمعرّف ارتباط. |
| `Serilog.Enrichers.Environment` | 3.0.1 | مرجع مصدر مباشر² | إضافة معلومات بيئة التشغيل إلى السجلات. |
| `Serilog.Enrichers.Process` | 3.0.0 | مرجع مصدر مباشر² | إضافة معرف العملية إلى السجلات. |
| `Serilog.Enrichers.Span` | 3.1.0 | مرجع مصدر مباشر² | ربط السجلات بمعرفات التتبع والامتدادات. |
| `Serilog.Enrichers.Thread` | 4.0.0 | مرجع مصدر مباشر² | إضافة معلومات خيط التنفيذ إلى السجلات. |
| `Serilog.Sinks.OpenTelemetry` | 4.3.0 | مرجع مصدر مباشر² | إرسال سجلات Serilog إلى مستقبل OTLP المهيأ. |
| `Shouldly` | 4.3.0 | اختبارات | تأكيدات اختبارات مقروءة. |
| `SonarAnalyzer.CSharp` | 10.38.0.16364 | أداة بناء مشتركة | تحليل ساكن وقت البناء وفق ترخيص Sonar Source-Available؛ ليس خدمة AI. |
| `Spectre.Console` | 0.57.2 | تثبيت مركزي فقط¹ | عرض مخرجات أدوات سطر الأوامر. |
| `Spectre.Console.Cli` | 0.57.2 | تثبيت مركزي فقط¹ | تعريف أوامر وأعلام أدوات CLI الموروثة. |
| `SQLite` | 3.54.1 | تثبيت مركزي فقط¹ | تثبيت مركزي لمكون SQLite في شجرة التبعيات؛ لا يغير قاعدة معاينة AI. |
| `SQLitePCLRaw.lib.e_sqlite3` | 3.53.3 | تثبيت مركزي فقط¹ | مكتبة SQLite الأصلية المستخدمة في موفر الاختبارات. |
| `SSH.NET` | 2026.0.1 | تثبيت مركزي فقط¹ | عميل SSH في شجرة الأدوات الاختيارية؛ لا تمنح Knowledge صلاحية تشغيل أدوات. |
| `StackExchange.Redis` | 3.5.0 | مرجع مصدر مباشر² | عميل مخزن يدعم بروتوكول Redis للخدمات الموروثة المهيأة له. |
| `StreamJsonRpc` | 2.26.150 | تثبيت مركزي فقط¹ | رسائل JSON-RPC فوق التدفقات في مكونات الأدوات. |
| `System.CodeDom` | 11.0.0 | تثبيت مركزي فقط¹ | تمثيل وتوليد شيفرة في أدوات التوافق والبناء. |
| `System.CommandLine` | 3.0.0 | تثبيت مركزي فقط¹ | تحليل أوامر التشغيل والترحيل وخياراتها. |
| `System.Composition` | 11.0.0 | تثبيت مركزي فقط¹ | حزمة تركيب خدمات MEF في شجرة أدوات Roslyn. |
| `System.Composition.AttributedModel` | 11.0.0 | تثبيت مركزي فقط¹ | سمات تعريف مكونات MEF. |
| `System.Composition.Convention` | 11.0.0 | تثبيت مركزي فقط¹ | قواعد تركيب مكونات MEF بالاصطلاح. |
| `System.Composition.Hosting` | 11.0.0 | تثبيت مركزي فقط¹ | مضيف تركيب مكونات MEF. |
| `System.Composition.Runtime` | 11.0.0 | تثبيت مركزي فقط¹ | تشغيل بنية تركيب MEF. |
| `System.Composition.TypedParts` | 11.0.0 | تثبيت مركزي فقط¹ | أجزاء MEF المكتوبة المستخدمة في أدوات البناء. |
| `System.Configuration.ConfigurationManager` | 11.0.0 | تثبيت مركزي فقط¹ | قراءة إعدادات .NET التقليدية لاعتمادات التوافق. |
| `System.Diagnostics.EventLog` | 11.0.0 | تثبيت مركزي فقط¹ | تكامل سجل أحداث Windows عند استخدامه. |
| `System.Drawing.Common` | 11.0.0 | تثبيت مركزي فقط¹ | دعم الرسومات في اعتمادات موروثة؛ لا يمثل مسار OCR. |
| `System.IdentityModel.Tokens.Jwt` | 8.25.0 | تثبيت مركزي فقط¹ | قراءة وإنشاء رموز JWT والتحقق من بنيتها. |
| `System.IO.Hashing` | 11.0.0 | تثبيت مركزي فقط¹ | دوال بصمات غير تشفيرية لمكونات النقل والتسلسل. |
| `System.IO.Packaging` | 11.0.0 | تثبيت مركزي فقط¹ | قراءة حاويات OPC الخاصة بصيغ Office. |
| `System.Management` | 11.0.0 | تثبيت مركزي فقط¹ | إدارة معلومات Windows في شجرة الأدوات الموروثة. |
| `System.Security.Cryptography.Pkcs` | 11.0.0 | تثبيت مركزي فقط¹ | تنسيقات ورسائل PKCS للتشفير والتوقيعات. |
| `System.Security.Cryptography.ProtectedData` | 11.0.0 | تثبيت مركزي فقط¹ | تكامل حماية بيانات نظام التشغيل في الاعتمادات المهيأة له. |
| `System.Security.Cryptography.Xml` | 11.0.0 | تثبيت مركزي فقط¹ | معالجة وتحقق التوقيعات والبيانات المشفرة في XML. |
| `System.Threading.RateLimiting` | 11.0.0 | تثبيت مركزي فقط¹ | تحديد معدل الطلبات والموارد. |
| `Testcontainers` | 4.17.0 | اختبارات | إنشاء حاويات مؤقتة للاختبارات التي تحتاج بنية فعلية. |
| `Testcontainers.PostgreSql` | 4.17.0 | اختبارات | حاويات PostgreSQL لاختبارات التكامل المهيأة لها. |
| `Testcontainers.Redis` | 4.17.0 | اختبارات | حاويات Redis لاختبارات التكامل المهيأة لها. |
| `UAParser` | 3.1.47 | مرجع مصدر مباشر² | تحليل تعريف المتصفح والجهاز في إدارة الجلسات. |
| `xunit.runner.visualstudio` | 4.0.2 | اختبارات | تشغيل xUnit من VSTest وبيئات التطوير. |
| `xunit.v3.mtp-off` | 4.0.4 | اختبارات | إطار اختبارات xUnit مع مسار VSTest المختار. |

## جميع تبعيات الويب المباشرة

النسخ التالية مأخوذة من ملفات القفل، وليست حدود `^` أو `~` في package.json. «—» تعني أن الحزمة ليست تبعية مباشرة لذلك التطبيق، وقد توجد اعتمادًا انتقاليًا. مصطلح «تطوير» يشمل البناء والتحليل والاختبارات؛ لا يعني أن كل هذه الأدوات تُشحن للمتصفح.

| المكتبة | Dashboard | Admin | النطاق | الترخيص المعلن في القفل | الدور |
| --- | --- | --- | --- | --- | --- |
| `@hookform/resolvers` | — | 7.0.10 | واجهة | MIT | ربط تحقق نماذج React Hook Form بمخططات التحقق. |
| `@microsoft/signalr` | 11.0.0 | 11.0.0 | واجهة | MIT | اتصالات الإشعارات/المحادثات الآنية الموروثة. |
| `@playwright/test` | 1.65.2 | 1.65.2 | تطوير | Apache-2.0 | اختبارات المتصفح بالعقود المحاكية والمسار الحي المنفصل. |
| `@radix-ui/react-dialog` | 1.3.2 | 1.3.1 | واجهة | MIT | حوارات المستندات والمجموعات مع إدارة التركيز. |
| `@radix-ui/react-direction` | 1.2.1 | 1.2.0 | واجهة | MIT | تمرير اتجاه RTL/LTR لمكونات الواجهة. |
| `@radix-ui/react-dropdown-menu` | 2.2.2 | 2.2.1 | واجهة | MIT | قوائم الإجراءات وإدارة التنقل بلوحة المفاتيح. |
| `@radix-ui/react-label` | 2.1.18 | 2.1.17 | واجهة | MIT | ربط تسميات الحقول بعناصر الإدخال. |
| `@radix-ui/react-slot` | 1.5.1 | 1.5.0 | واجهة | MIT | تركيب المكونات مع الحفاظ على خصائص العنصر. |
| `@tailwindcss/vite` | 4.3.5 | 4.3.5 | تطوير | MIT | ربط توليد CSS الخاص بـTailwind ببناء Vite. |
| `@tanstack/react-query` | 5.108.4 | 5.108.4 | واجهة | MIT | جلب بيانات API وحالات التحميل والتحديث وإبطال الذاكرة المؤقتة. |
| `@tanstack/react-virtual` | 3.14.32 | — | واجهة | MIT | عرض قوائم كبيرة بعناصر مرئية محدودة في الواجهة الموروثة. |
| `@types/node` | 26.6.11 | 26.6.11 | تطوير | MIT | أنواع واجهات Node لأدوات التطوير. |
| `@types/qrcode` | 1.5.6 | 1.5.6 | تطوير / واجهة | MIT | تعريفات TypeScript لمولد QR. |
| `@types/react` | 19.3.3 | 19.3.3 | تطوير | MIT | تعريفات TypeScript لـReact. |
| `@types/react-dom` | 19.3.0 | 19.3.0 | تطوير | MIT | تعريفات TypeScript لعارض React في المتصفح. |
| `@vitejs/plugin-react` | 6.3.1 | 6.3.1 | تطوير | MIT | تحويل React وتحديثه أثناء التطوير في Vite. |
| `autoprefixer` | — | 10.7.1 | تطوير | MIT | إضافة بادئات CSS المطلوبة في مسار بناء الإدارة. |
| `class-variance-authority` | 0.7.1 | 0.7.1 | واجهة | Apache-2.0 | تعريف تنويعات مظهر الأزرار والمكونات. |
| `clsx` | 2.1.1 | 2.1.1 | واجهة | MIT | دمج أسماء أصناف CSS شرطيًا. |
| `cmdk` | 1.1.1 | — | واجهة | MIT | قائمة أوامر وتنقل سريع. |
| `eslint` | 10.16.0 | 10.16.0 | تطوير | MIT | تحليل JavaScript وTypeScript وفق قواعد المشروع. |
| `eslint-plugin-i18next` | 6.1.5 | 6.1.5 | تطوير | ISC | الكشف عن نصوص واجهة غير موصولة بالترجمة. |
| `eslint-plugin-jsx-a11y-x` | 0.2.1 | 0.2.1 | تطوير | MIT | فحص قابلية الوصول في عناصر JSX. |
| `eslint-plugin-react-hooks` | 7.1.1 | 7.1.1 | تطوير | MIT | فحص قواعد React Hooks. |
| `eslint-plugin-react-refresh` | 0.5.8 | 0.5.8 | تطوير | MIT | التحقق من ملاءمة الوحدات للتحديث أثناء التطوير. |
| `globals` | 17.15.0 | 17.15.0 | تطوير | MIT | تعريف المتغيرات العامة المسموحة لأداة التحليل. |
| `i18next` | 27.2.11 | 27.2.10 | واجهة | MIT | رسائل وترجمات الواجهة. |
| `i18next-browser-languagedetector` | 8.3.1 | 8.3.1 | واجهة | MIT | تحديد اللغة من تفضيلات المتصفح والتخزين. |
| `lucide-react` | 1.87.0 | 1.87.0 | واجهة | ISC | أيقونات SVG لمكونات React. |
| `qrcode` | 1.5.4 | 1.5.4 | واجهة | MIT | توليد رموز QR في واجهات الهوية/الإعدادات. |
| `react` | 19.3.1 | 19.3.1 | واجهة | MIT | إنشاء مكونات واجهة المستخدم وحالتها. |
| `react-dom` | 19.3.1 | 19.3.1 | واجهة | MIT | عرض مكونات React في المتصفح. |
| `react-hook-form` | — | 7.92.0 | واجهة | MIT | إدارة حالة نماذج لوحة الإدارة والتحقق منها. |
| `react-i18next` | 18.0.3 | 18.0.3 | واجهة | MIT | ربط الترجمة بدورة عرض React. |
| `react-router-dom` | 7.18.7 | 7.18.7 | واجهة | MIT | مسارات واجهة المتصفح والتنقل بينها. |
| `sonner` | 2.0.8 | 2.0.8 | واجهة | MIT | تنبيهات نجاح وفشل الإجراءات داخل الواجهة. |
| `tailwind-merge` | 3.7.3 | 3.7.3 | واجهة | MIT | إزالة تعارض أصناف Tailwind المركبة. |
| `tailwindcss` | 4.3.5 | 4.3.5 | تطوير | MIT | نظام أصناف CSS لتنسيق الواجهات. |
| `typescript` | 6.0.3 | 6.0.3 | تطوير | Apache-2.0 | التحقق من الأنواع وتحويل لغة TypeScript وقت البناء. |
| `typescript-eslint` | 8.74.0 | 8.74.0 | تطوير | MIT | تحليل TypeScript باستخدام ESLint. |
| `vite` | 8.4.1 | 8.4.1 | تطوير | MIT | خادم التطوير وبناء ملفات الويب النهائية. |
| `zod` | — | 4.6.7 | واجهة | MIT | مخططات تحقق الأنواع/المدخلات في لوحة الإدارة. |

## مجانية التشغيل والتراخيص

المسار المحلي المورّد لا يحتاج شراء اشتراك نموذج أو مفتاح خدمة توليد مدفوعة. المؤسسة توفر العتاد والتخزين والكهرباء. وجود SDK لخدمة خارجية في الأساس الموروث لا يفعّلها ولا يجعل تسعير تلك الخدمة مجانيًا.

- شيفرة التطبيق تخضع لإشعارات [MIT والأصل](../LICENSE) و[NOTICE](../NOTICE). تبقى حقوق ناشري المكونات وتراخيصهم مستقلة.
- مكتبات Microsoft والواجهة تحمل تراخيصها المعلنة؛ يوضح جدول npm التعبير الموجود في ملف القفل. قائمة .NET الكاملة للترخيص لا تستنتج من بادئة اسم المكتبة.
- Finbuckle المثبت هنا هو **10.2.0** مع محولي EF من مصدر منسوب. يحافظ على مسار Apache-2.0 الوارد في [إشعارات التوزيع](../THIRD-PARTY-NOTICES.md). لا ننتقل تلقائيًا إلى حزم v11 الرسمية ذات شروط رسوم الصيانة المختلفة.
- Hangfire يتيح مسار LGPL-3.0-or-later إضافة إلى خيار تجاري؛ احتفظ بالإشعارات ومتطلبات توزيعه. SonarAnalyzer.CSharp أداة بناء تحت Sonar Source-Available وليست ترخيص MIT؛ لذلك لا نصف جميع التبعيات بأنها تحمل الترخيص نفسه أو أنها كلها OSI.
- كود llama.cpp مرخص MIT. يحتفظ نموذج **Qwen3.5-4B الأصلي** بـ[ترخيص Apache-2.0](../licenses/models/qwen3.5-4b/LICENSE)، بينما يُعرّف ملف Unsloth Q4_K_M ومراجعته وبصمته بصورة مستقلة في [بيانات التوليد الحالية](../validation/generation-model-metadata.json). ويحتفظ خط أساس Qwen3-4B-Instruct-2507 بـ[ترخيصه](../licenses/models/Qwen3-4B-Instruct-2507/LICENSE) و[بياناته السابقة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-model-qwen3-4b-baseline-metadata.json)؛ لا يختلطان بمرشح Qwen3.5.
- تصرّح بطاقتا Qwen الرسميتان للأصل وملف GGUF الخاص بـ**Qwen3-Embedding-0.6B** بترخيص Apache-2.0. يحتفظ المشروع بـ[نص الترخيص](../licenses/models/qwen3-embedding-0.6b/LICENSE) و[مذكرة المصدر](../licenses/models/qwen3-embedding-0.6b/README.md) و[مراجعة الملف وبصمته](../validation/embedding-model-metadata.json). مرجع بطاقة الأصل المفحوصة لا يثبت وحده تطابقًا عدديًا أو سلسلة تحويل مع ذلك الإصدار؛ اختبار المتجهات مسجل منفصلًا.
- تصريح **MIT لنموذج E5-base مأخوذ من بطاقة الأصل intfloat**. مستودع تحويل GGUF السابق لدى keisuke-miyako لا يقدم ملف LICENSE منفصلًا أو حقل SPDX؛ لذلك لم ننسب إليه تصريحًا مستقلاً ولم ننشئ LICENSE مختلقًا. توثق [مذكرة المصدر والترخيص](../licenses/models/multilingual-e5-base/README.md) هذا الحد، وتسجل [بيانات خط الأساس](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/embedding-model-e5-base-baseline-metadata.json) الملف والبصمة والمراجعتين. الأوزان تُنزّل منفصلة ولا تُضمّن في Git.
- Tesseract وملفات `tessdata_fast` المحددة تحت Apache-2.0. أداة Poppler منفصلة تحت GPL؛ يجب حفظ إشعارات الحزمة ومقتضيات مصدرها المطابق عند توزيعها. يربط [توثيق OCR](features/ocr.md#dependencies-and-primary-sources) المصادر والتراخيص الأساسية، ولا يحوّل استدعاء CLI ترخيصه إلى MIT.
- whisper.cpp والأصل OpenAI Whisper تحت MIT، مع [ترخيص الأداة](../licenses/runtime/whisper.cpp/LICENSE) و[ترخيص النموذج](../licenses/models/whisper-base/LICENSE) محفوظين. تحدد [بيانات الأصل والتحويل](../validation/meeting-model-metadata.json) ملف النموذج وبصمته. أصول النموذج والاختبار الصوتي تُنزّل منفصلة ولا تُضاف أوزانها أو تسجيلها إلى Git.
- FFmpeg المحلي الاختياري يخضع لترخيص بنائه: يشرح [المشروع](https://ffmpeg.org/legal.html) أساس LGPL-2.1-or-later والأجزاء الاختيارية التي تجعل البناء تحت GPL. لا ننسب كل حزم FFmpeg إلى تعبير ترخيص واحد دون فحص خيارات البناء واعتماداته.
- يطابق جرد [NuGet](../licenses/nuget-licenses.csv) و[npm](../licenses/npm-licenses.csv) ملفات القفل للإصدار 1.0.0. تشمل القائمة أدوات التطوير. تُنزّل النماذج منفصلة عن حزمة المصدر.

## التجارب والخيارات التي لا تعني خدمة مكتملة

[تجربة FluxIndex](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/fluxindex-spike/FluxIndexCompatibility.csproj) تثبت حزمًا خارج قائمة التطبيق: FluxIndex.Storage.PostgreSQL 0.110.0 مع EF/Npgsql 11. هي تجربة توافق بنية، وليست دليلًا على دمج محرك استرجاع أو طبقة صلاحيات جديدة. Docling وDocling Serve وpgvector مذكورة كخيارات في الدراسة؛ لا يُعلن أي منها خدمة شغالة بمجرد ورود الاسم في وثيقة أو ملف nuspec.

استخدم [قيود النسخة](../KNOWN-LIMITATIONS.md) و[نتائج التحقق](validation.md) للحالة الفعلية. جرى تحديث الجرد لمسارات OCR والتفريغ وAutomation المدمجة، مع إبقاء التنفيذ الفعلي والجودة والتشغيل المتكامل أبعادًا مستقلة. أي تغيير لاحق في نموذج أو أداة أو موصل يحتاج تحديث المصدر والترخيص والقياس.

## English reading guide

This inventory lists every central .NET package pin and every direct dependency of both web clients, using checked-in manifests and lockfiles. A central pin is not proof that a package is loaded by the Knowledge service. Optional inherited adapters are distinguished from the local AI deployment. The supplied path requires no paid AI API, while third-party licenses and infrastructure costs remain distinct. Runtime, model, retrieval and validation results must be read separately; package version metadata alone is not compatibility or security certification.
