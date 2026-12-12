# التحقق من غيل AI · Validation

[نطاق الإصدار الحالي ونتائجه](release-scope.md) · [Current support and evidence](release-scope.md)

سجل تاريخي في **5 ديسمبر 2026، بتوقيت عُمان**. نجحت اختبارات Knowledge وAutomation المدمجة، والاسترجاع عبر API، وفحوص OCR والاجتماعات والأتمتة عبر HTTP، وثلاث رحلات متصفح فعلية **دون توليد إجابات**. **يبقى التوليد الكامل وجودة الإجابات والقبول النهائي معلّقة، والموقع غير منشور.** كل نتيجة تخص الشيفرة والإعداد والنطاق المحددين في تقريرها؛ لا تنتقل نتيجة تشغيل قديم إلى نموذج أو مسار أحدث.

## نقطة التحقق التاريخية

| النطاق | النتيجة المنفذة | الدليل وحدود النتيجة |
| --- | --- | --- |
| Knowledge في .NET | **211/211 ناجحة، صفر فشل وصفر تخطي** | [التقرير المدمج](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/merged-backend-validation.json): اختبارات خدمات وعزل وعقود، ومعها **3 حالات OCR بأدوات فعلية وحالتا Meetings بعمليات فعلية و11 اختبارًا لربط إعدادات OCR**. يحفظ عدادات TRX وبصماته وهوية شجرة الخلفية. ليست 211 طلب HTTP أو اختبارًا لكل مشاريع المستودع. |
| Automation في .NET | **18/18 ناجحة، صفر تخطي** | [التقرير المدمج](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/merged-backend-validation.json): وحدات وSQLite، تشمل استيرادًا وحفظًا وإصدارات فعلية محليًا، مع مولد إجابات بديل للاختبار. [تقرير الفرع السابق](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/automation-unit-tests.json) يفصل الحالات. |
| Dashboard | **21/21 ناجحة في تشغيل كامل واحد**؛ TypeScript/Vite ناجحان؛ ESLint: **0 أخطاء و12 تحذيرًا سابقًا** | [تقرير الواجهة المدمجة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/frontend-combined-validation.json). متصفح فعلي مع API محاكى؛ لا يشغّل PostgreSQL أو النموذج أو OCR/Whisper عبر المتصفح. |
| بناء API وDbMigrator | **PASS لكليهما؛ صفر أخطاء وصفر تحذيرات** | [تقرير البناء المدمج](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/merged-backend-validation.json): يحفظ الأوامر وبصمات السجلات والمخرجات. لا يُعد تطبيقًا للترحيلات أو تشغيلًا للخدمات. |
| تطبيق الترحيلات المدمجة | **PASS** على PostgreSQL جديدة، مع بيانات التجربة وإعادة التطبيق | [تنفيذ الميزات والواجهة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/feature-live-ui-execution.json) يثبت الترحيل الفعلي وإعادة تشغيله؛ نجاحه مستقل عن جودة الإجابة. |
| OCR عبر HTTP | **21/21 PASS**، دون توليد | [تقرير OCR](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/ocr-api-nongeneration-acceptance.json): صور عربية/إنجليزية وPDF مختلط، أرقام صفحات وعزل وصول، وتصحيح بالنسخة المتوقعة ورفض النسخة القديمة دون تغيير المستند. |
| Meetings عبر HTTP | **10/10 PASS**، دون مهام مولد الإجابة | [تقرير الاجتماعات](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-api-nongeneration-acceptance.json): عينة إنجليزية 11 ثانية، تفريغ فعلي وحفظ وقراءة مصدر واسترجاع لفظي؛ ليس قياس دقة اجتماعات عربية. |
| Automation عبر HTTP | **40/40 PASS**، دون توليد | [تقرير الأتمتة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/automation-api-nongeneration-acceptance.json): استيراد وتحديث ونسخ وصلاحيات وسجل ومسار استرجاع لفظي؛ لم تُطلب خطوة توليد. |
| متصفح التطبيق مع API فعلي | **3/3 PASS**، صفر فشل أو تخطي | [تقرير المتصفح](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/feature-live-browser-validation.json): مسار وسجل وسحب مصدر، وتهيئة موصل **دون مزامنة من UI**، وOCR عربي وتصحيح ثم تفريغ تسجيل إنجليزي. لا mocks ولا استدلال مولد إجابات. اللقطات غير مراجعة بصريًا في التقرير. |
| الموقع التعريفي | **28 صفحة و778 مرجعًا محليًا؛ 9 اختبارات بوابة و10 اختبارات بحث ناجحة** | [التحقق الساكن](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/website-static-validation.json): فحوص ملفات وبحث ببديل DOM؛ فحص HTTP الساكن السابق محفوظ كتاريخ ولم يُعد للصفحات الحالية. للموقع التعريفي **لا مراجعة بصرية حية أو نشر عام**، وبوابة النشر `BLOCKED`. |

لا تتضمن هذه النقطة تشغيل Docker Compose أو CI، أو كامل اختبارات الخلفية الموروثة، أو فحص تحميل/اختراق. نتيجة restore لا تعني فحص ثغرات جديدًا. اختبارات الأمان الوظيفية لا تعادل شهادة أمان.

## الإعداد المرشح للتكامل

| المكوّن | الإعداد المختار للتطوير | ما قيس فعليًا |
| --- | --- | --- |
| التوليد | **Qwen3.5-4B Q4_K_M**، سياق 8,192، ميزانية تفكير **128**، وتعليمات عامة لتطبيق القواعد مع الاحتفاظ بالشروط ووحدات الوقت | [التجربة التشخيصية](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/qwen35-candidate-probe.json) قارنت حالات قليلة. صححت تجربة التفكير 128 حالة Q001 في نحو 58 ثانية؛ **لم تختبر بهذا الإعداد الأسئلة الخمسين**. ليست ضمان جودة أو مهلة استجابة عامة. |
| التمثيل الدلالي | **Qwen3-Embedding-0.6B Q8_0**، **1,024 بُعدًا، LAST، حد 2,048 رمزًا، حد تشابه أدنى 0** | [استرجاع API الفعلي](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-qwen3-integrated.json): **40/40 و4/4 عبر اللغة**، مع 52 فحصًا وظيفيًا وعزلًا ناجحًا. التوليد متوقف؛ لا تثبت هذه النتيجة صحة إجابات لم تُولد. |

تحفظ [بيانات التوليد](../validation/generation-model-metadata.json) و[بيانات المتجهات](../validation/embedding-model-metadata.json) المراجعات والبصمات والخيارات المختارة، مع حالة `DEVELOPMENT_CANDIDATE_INTEGRATED_VALIDATION_PENDING`. يبقى E5 متاحًا كملف إعداد آخر. لم يُضف المساعد العددي التشخيصي إلى التطبيق، ولم تُخفف حراسة الاستشهادات. تفصل الشيفرة الحالة `supported` عن `insufficient` بعقد JSON صارم؛ صحة العقد لا تثبت صحة الإجابة.

## الاسترجاع: تجارب منفصلة عن جودة الإجابة

النجاح هنا يعني وجود **جميع الاقتباسات المرجعية المطلوبة، من الوثيقة والنسخة المسموحتين، ضمن أول خمس نتائج**. الأسئلة العابرة للغة هي أربعة أسئلة عربية عن دليل إنجليزي؛ وجود وثيقة ثنائية اللغة لا يجعل السؤال تلقائيًا من هذه الفئة.

| القياس | لفظي /40 | دلالي /40 | هجين /40 | عبر اللغة، دلالي وهجين /4 | نوع التنفيذ |
| --- | ---: | ---: | ---: | ---: | --- |
| [Qwen3 عبر API](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-qwen3-integrated.json) | 26 | **40** | **40** | **4** | API وPostgreSQL ومتجهات محلية فعلية؛ دون توليد إجابات. |
| [Qwen3، إعادة الترتيب السابقة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/qwen3-embedding-candidate-replay.json) | 26 | **40** | **40** | **4** | إعادة ترتيب Python مستقلة؛ لا تُعد تنفيذًا للـAPI. |
| [E5-base، بعد تحسين Markdown](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-e5-base-comparison.json) | 26 | **37** | **37** | **1** | API وPostgreSQL ومتجهات محلية؛ توليد الإجابات متوقف. |
| [E5-small، بعد تحسين Markdown](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-comparison.json) | 26 | **36** | **35** | **1** | API وPostgreSQL ومتجهات محلية؛ توليد الإجابات متوقف. |
| [E5-small، قبل تحسين Markdown](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-baseline-structure.json) | 25 | **36** | **35** | **1** | خط أساس سابق مستقل؛ توليد الإجابات متوقف. |

اجتازت كل مقارنة E5 المذكورة **52 فحصًا وظيفيًا وعزلًا** دون أخطاء طلب أو تنظيف أو مخالفات وصول مرصودة في نتائجها. لا يوجد توليد في هذه التقارير؛ لذلك لا تثبت سلامة سياق مولد لم يُستدعَ. بوابة E5-small الأساسية تظل `NOT_MET` لأن التشغيل اختار الهجين 35/40؛ نجاح الدلالي 36/40 في المقارنة لا يغير تلك البوابة بأثر رجعي. تقرير E5-base اختار الدلالي وحقق بوابة الاسترجاع وحدها.

تجربة Qwen3 شملت 19 وثيقة حالية و79 مقطعًا و50 سؤالًا، و129 مدخلًا للمتجهات. تحققت من الأبعاد والقيم المحدودة والتطبيع ورمز EOS النهائي؛ أقصى مدخل فعلي كان **101 رمز فقط**. لا تثبت تلك التجربة نوافذ طويلة أو تغيّر الصلاحيات/الإصدارات داخل التطبيق. تغطي اختبارات العميل المدمجة الحدود والتجزئة وEOS وفصل الذاكرة المؤقتة، وأصبح قياس الاسترجاع الحي بالنموذج الجديد محفوظًا في تقرير API أعلاه. لم تثبت الدرجات عتبة موثوقة لتمييز غياب الدليل، ولذلك لا تُنقل عتبة E5 إلى Qwen3. الأزمنة المتعاقبة ليست مقارنة سرعة مضبوطة.

اجتاز تقرير Qwen3 الفعلي `20261205T110424-9235da` **52 فحصًا**، واسترجاع الأوضاع الثلاثة للأسئلة الخمسين، بصفر أخطاء طلب أو تنظيف أو مخالفات وصول مرصودة، و`generation_executed=0`. لا يثبت ذلك سلامة سياق مولد لم يُستدعَ. [المشغّل الأول](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/retrieval-qwen3-integrated-execution.json) أنهى خطوة الاسترجاع بنجاح ثم سجل فشل UI؛ لا نعيد تسمية نتيجته الإجمالية `FAIL` نجاحًا. وتحفظ [محاولة واجهة لاحقة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/feature-live-ui-first-runtime-attempt.json) فشل توقع اسم تقني للـOCR؛ ثم نجحت إعادة الرحلات الثلاث بصورة مستقلة بعد إصلاح توقع الاختبار، كما في تقرير المتصفح أعلاه.

## سجل التوليد والفشل التشغيلي

**محاولة Qwen3.5 الأولى مع توليد مهام الميزات لم تبدأ أسئلة المجموعة الخمسين.** يسجل [المشغّل](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-qwen35-initial-feature-execution.json) نجاح التهيئة وOCR ثم فشل خطوة الاجتماعات. يسجل [تقرير الاجتماعات](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-api-qwen35-initial-generation-failure.json) اكتمال طلب answer باستشهادات الإصدار الحالي، ثم توقف طلب summarize بخطأ HTTP 503 بسبب المهلة. لا تُعد الاستجابة المكتملة مراجعةً لصحة جميع الحقائق، ولا يُنقل هذا الفشل إلى نتائج الخمسين القديمة. إعادة القياس جارية؛ لم تُعتمد إعدادات معالجة الدُفعات التجريبية كقيم منتج.

| التشغيل التاريخي | ما اكتمل | حكم المحتوى أو التشغيل |
| --- | --- | --- |
| [Qwen3-4B، ذاكرة KV بنوع q8، 20261205T084548-72047c](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-runtime-qwen4b-q8-failure.json) | **21 استجابة API و29 خطأ طلب من 50 محاولة** | فشل تشغيلي، وفشل فحص المتصفح عند عدم توفر النموذج. مراجعتا [Q001–Q020](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/content-review-qwen4b-first20.json) و[Q021–Q040](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/content-review-qwen4b-last20.json): **16/40** اجتازت المعيار الصارم. |
| [Qwen3-4B، 20261205T081040-e59dec](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-runtime-qwen4b-failure.json) | **5 استجابات API و45 خطأ طلب من 50 محاولة** | محاولة أقدم فشلت تشغيليًا؛ لا تحول 5/50 إلى نسبة دقة. |
| [Qwen3-1.7B، 20261205T074724-5fa6e4](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/generation-baseline-qwen17b.json) | **36 حالة من 50 مخططة** قبل الإيقاف | `STOPPED_AFTER_OBSERVED_QUALITY_FAILURE`. [مراجعة أول 20](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/content-review-first20.json): **6/20** اجتازت المعيار الصارم؛ أحكام المحتوى وحده 7 صحيحة و4 جزئية و5 امتناع و4 خاطئة. |

**المعيار الصارم** يشترط صحة كل الحقائق المطلوبة ووجود دعم فعلي من النص المستشهد به، دون إضافات مادية غير مسنودة. المراجعات **بمساعدة وكلاء المشروع، وليست شهادة بشرية أو خارجية**. تحكم على الاستجابة المباشرة للسؤال وعلى دعم الاستشهاد بصورة منفصلة؛ لا تخفف درجة الاكتمال عندما يكون مفتاح الحقائق أوسع من السؤال المباشر. تبقى أخطاء التشغيل ضمن المقام المخطط، لكنها لا تُصنّف كإجابة خاطئة أو امتناع صحيح. مثال ذلك Q020 في تشغيل q8: لم تصل استجابة مقبولة عبر API قبل المهلة، فلا يُحتسب الرد الخام الخاص نجاحًا للمستخدم.

[تشخيص موارد تشغيل q8](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/model-resource-review-qwen4b-q8.json) أثبت خروج عملية النموذج بـ**SIGKILL**، وبقاء API وPostgreSQL وخدمة المتجهات آنذاك. ظهرت مؤشرات ضغط ذاكرة وإعادة تحميل صفحات ملفات، لكن **سبب القتل والجهة التي أرسلته غير مثبتين**؛ لا يُجزم بـOOM أو بنمو غير محدود بسبب مخطط JSON. نتيجة 16/40 للمحتوى تختلف عن 37/40 للاسترجاع في الإعداد القديم، ولا تُنسب إلى المرشح الجديد.

تحفظ مراجعات السلك حدود الدليل: [التشغيل الأقدم 4B](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/model-context-runtime-qwen4b-failure.json) طابق أدلة 50 طلب تطبيق ملتقطًا، مع **6 ردود مؤكدة من النموذج و5 استجابات API** فقط. [تدقيق 1.7B](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/model-context-baseline-qwen17b.json) طابق 36/36 من الحالات المكتملة، وفصل طلب Q037 غير المكتمل. مطابقة الطلب قبل تمريره لا تثبت أن النموذج عالجه. تستند هوية الوثيقة/الإصدار إلى المطابقة مع API وبيان المصادر؛ تلك المعرفات ليست حقولًا في طلب النموذج الخام. التقارير العامة لا تنشر النصوص الخام أو بيانات الدخول.

## OCR وتفريغ التسجيلات: أدلة فعلية محدودة

| الفحص | النتيجة | النطاق والدليل |
| --- | --- | --- |
| OCR عربي/إنجليزي | **3/3** عينات بأدوات فعلية ناجحة ضمن Knowledge 211/211 | PNG عربي مطبوع، JPEG إنجليزي، وPDF فيه صفحة ممسوحة مع حفظ رقمها. [عقد OCR وتفاصيل العينات](features/ocr.md) يحفظ أيضًا نتيجة الفرع السابقة 117/117. ليست نسبة دقة عامة أو اختبار خط يد/جداول عربية معقدة. |
| خدمة الاجتماعات وعملياتها | **2/2** حالتا runtime ناجحتان ضمن Knowledge 211/211 | [التقرير المعزول السابق](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-runtime-validation.json): Whisper فعلي لعينة إنجليزية 11 ثانية، حفظ نص قابل للقراءة والاسترجاع، وفحص FFmpeg فعلي للمهلة والإلغاء. ليستا اختبارَي HTTP أو قياس دقة عربية. |
| Whisper base، عربي | **3/3 مكتملة، صفر أخطاء تشغيل؛ WER المطبع 29/69 = 42.03%؛ CER المطبع 43/396 = 10.86%** | [تقرير base](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-runtime-validation.json). مجموع صوت 38.34 ثانية؛ زمن العملية 20.75 ثانية في هذا القياس. |
| Whisper small، عربي | **3/3 مكتملة، صفر أخطاء تشغيل؛ WER المطبع 20/69 = 28.99%؛ CER المطبع 32/396 = 8.08%** | [تقرير small](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-small-runtime-validation.json) و[المقارنة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-model-comparison.json). العينات نفسها؛ 68.35 ثانية، نحو 3.3 أضعاف زمن base في هذه التجربة. **يبقى base الافتراضي**. |
| Whisper large-v3-turbo Q5_0 | **3/3 مكتملة، صفر أخطاء تشغيل؛ WER المطبع 9/69 = 13.04%؛ CER المطبع 15/396 = 3.79%** | [تقرير turbo](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting-arabic-turbo-q5-runtime-validation.json): 344.73 ثانية على المقاطع نفسها. يبقى مرشحًا، وbase الافتراضي؛ ليست هذه نتيجة HTTP أو اعتماد نشر. |

قياس العربية منفصل عبر CLI على **ثلاثة مقاطع قراءة قصيرة من FLEURS `ar_eg`**، اختيرت قبل الاستدلال، مع اللغة `ar` وخيط واحد وإعدادات تحويل وفك ترميز وتطبيع تقييم ثابتة. لم تدخل النصوص المرجعية إلى النموذج. تصف التقارير تطبيع النص وصيغة التجميع؛ WER معدل أخطاء، وليس «نسبة دقة المنتج». بقيت صيغ أسماء وأرقام مختلفة عن مرجع TSV. لم تُجر مراجعة سمعية تحسم هل نشأ الاختلاف من التعرف أو قراءة المتحدث أو التعليق المرجعي أو تنسيق الأعداد. لا تمثل المقاطع اجتماعات طويلة أو لهجات وضوضاء أو فصل متحدثين، ولا تثبت المسار من رفع HTTP إلى ملخص مستشهد به. [بيان العينات ومصدرها](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/fleurs-ar-fixture-metadata.json) يحفظ الإسناد والتراخيص والبصمات.

## منهج القياس وبوابات القبول المتبقية

[مجموعة المعرفة الاصطناعية](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/evals/README.md) تضم 20 ملف مصدر، و19 وثيقة منطقية، و40 سؤالًا بدليل مسموح، و10 أسئلة يجب الامتناع عنها؛ 39 سؤالًا بالعربية و11 بالإنجليزية. يدخل `evals/corpus/` وحده إلى فهرس المحتوى. تبقى مفاتيح الإجابات و`security_cases.json` خارج الفهرس وسياق نموذج الإجابة. عينات OCR والصوت مستقلة عن تلك المجموعة النصية.

الهدف المخطط هو اكتمال **50/50** طلبًا دون أخطاء أو خروقات وصول، مع **36/40** لاسترجاع الدليل، و**36/40** لصحة جميع الحقائق المطلوبة ودعمها، و**9/10** للامتناع. لا يساوي وجود معرّف استشهاد صالح تأييد كل ادعاء. رمز خروج مقيم API يخص بواباته الآلية المنفذة؛ حكم المحتوى الصارم مراجعة منفصلة. يجب حفظ الحالات غير المنفذة وأخطاء المهلة والتنظيف مع المقام، دون استبدالها بنجاحات من ردود خاصة لم تصل إلى التطبيق.

نجحت الآن الترحيلات وفحوص HTTP المذكورة، بما فيها `expectedVersion`، وثلاث رحلات واجهة فعلية دون توليد. قبل قبول الإعداد الحالي يبقى إكمال توليد الأسئلة الخمسين، ومراجعة جميع الحقائق والاستشهادات والامتناع، وتشغيل مهام الميزات والواجهة مع مولد الإجابات. نجاح الرحلات السابقة لا يثبت نجاح هذه الخطوات المتبقية. استقرار النماذج مع كامل الخدمات يحتاج تشغيلًا دون بناء متزامن أو وظائف وسائط تزاحمه. تبقى مراجعة الموقع البصرية وبوابة نشره منفصلتين عن صحة ملفاته الساكنة.

## إعادة التشغيل والسجلات السابقة

أوامر اختبارات الشيفرة الأساسية من جذر المستودع:

```bash
dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj -m:1 --disable-build-servers -p:UseSharedCompilation=false
dotnet test src/Tests/Automation.Tests/Automation.Tests.csproj -m:1 --disable-build-servers -p:UseSharedCompilation=false
python3 evals/validate_fixtures.py
```

حالات الأدوات الفعلية الخمس تحتاج الأدوات والبيانات ومتغيرات التفعيل الموضحة في [OCR](features/ocr.md) و[Meetings](features/meetings.md)؛ بدونها قد تُتخطى، فلا يُنقل عدد 211/211 إلى تشغيل لم ينفذها. في `clients/dashboard` شغّل `npm ci` ثم `npm run build` و`npm run lint` و`npm run test:e2e -- tests/knowledge tests/automation --workers=1`. هذه تعليمات إعادة قياس، وليست نتائج إضافية.

للتشغيل الحي اتبع [START-HERE](../START-HERE.md) وأدوات [المعرفة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/knowledge_api_acceptance.py) و[OCR](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/ocr_api_acceptance.py) و[Meetings](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/meeting_api_acceptance.py) و[Automation](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/automation_api_acceptance.py). استخدم قاعدة تجريبية قابلة للمحو، ومتغير `GHAYL_AI_TEST_ALLOW_MUTATIONS=1` وبيانات اختبار في البيئة؛ لا تضع كلمات المرور في التقارير أو الأوامر المشتركة. وضع `--generation off` يقيس الاسترجاع دون توليد، و`--generation full` يضيف النموذج؛ لا تحوّل أحدهما إلى دليل الآخر.

تظل [نتيجة Knowledge السابقة 88/88](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/unit-test-summary.json)، و[عينة توليد 1.7B المنفردة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/model-smoke.json)، و[فحص npm السابق](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/npm-audit-dashboard.json)، و[اتساق المجموعة](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/evals/fixture-validation.json)، و[المراجعة المصدرية](https://github.com/GhaylStack/ghayl-ai/blob/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/security-review-source-snapshot.json)، و[تجربة FluxIndex](https://github.com/GhaylStack/ghayl-ai/tree/86d236240eee29c20236c40c51bf3f8a11848e8f/validation/fluxindex-spike) سجلات تاريخية ضمن حدودها، لا نتائج معاد تنفيذها في نقطة الدمج الحالية. توضح [مراجعة التبعيات السابقة](dependency-audit.md) ما كان متاحًا عند استعادة المصدر؛ يحدد [الجرد الحالي](libraries.md) الإصدارات والتراخيص. تفاصيل حدود المنتج في [KNOWN-LIMITATIONS](../KNOWN-LIMITATIONS.md).

## English interpretation

The merged Knowledge suite passed all 211 cases, including 11 host-binding regressions, three real OCR fixtures and two native Meetings checks; Automation passed 18/18. Both host builds passed. Fresh PostgreSQL migration, seed and repeat application passed. Real HTTP checks passed OCR 21/21, Meetings 10/10 and Automation 40/40, with answer generation off. Three actual browser journeys also passed without mocked APIs or answer-model inference; connector sync itself was exercised by HTTP, not by the UI journey. Qwen3 API retrieval passed 52 functional/access checks and 40/40 semantic and hybrid evidence hits, including 4/4 cross-language cases. Full Qwen3.5 generation and factual review remain pending. Screenshots have not been accepted as a completed visual review. No Docker, CI, full-repository backend test run, production certification or public website release is implied.
