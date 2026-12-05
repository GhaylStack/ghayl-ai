# تشغيل غيل AI

الإصدار `0.1.0-preview.1` تطبيق مستقل. لا تحتاج تثبيت غيل ستاك قبله. المستودع خاص؛ يلزم حساب GitHub مخول لنسخه.

## 1. المسار السهل: معاينة محلية بالحاويات

المتطلبات: Linux x86_64، Python 3، ومحرك حاويات محلي مع Compose. يمكن استخدام Docker Engine المجاني على Linux؛ لا تفترض أن ترخيص Docker Desktop مجاني لكل مؤسسة.

```bash
git clone --branch work/ghayl-ai-preview https://github.com/GhaylStack/ghayl-ai.git
cd ghayl-ai
python3 scripts/prepare-local.py
docker compose --env-file deploy/local/.env -f deploy/local/compose.yml up --build -d
docker compose --env-file deploy/local/.env -f deploy/local/compose.yml ps
```

يشكل الملف المرفق PostgreSQL وخدمتين محليتين عبر llama.cpp للإجابة والبحث الدلالي، وAPI وDashboard وMailpit، ثم يشغل تهيئة بيانات تجريبية صريحة. ينزل الأمر الأول نموذج Qwen3-4B-Instruct-2507 Q4_K_M من توزيع Unsloth (قرابة 2.50 جيجابايت) ونموذج multilingual-e5-base Q8_0 من توزيع keisuke-miyako (قرابة 303 ميجابايت)، من مراجعتين محددتين ويتحقق من SHA-256 قبل استخدامهما. تحتاج مرحلة التثبيت والبناء الأولى إلى الإنترنت؛ المستندات والأسئلة تعالجها الخدمات المحلية.

يكتب التحضير كلمات مرور عشوائية في `deploy/local/.env` بصلاحية ملف خاصة عندما يدعمها النظام. لا يستبدل إعدادات أو نموذجًا موجودًا بصمت. للاحتفاظ بنماذج أخرى استخدم `--skip-model` وضع نموذج الإجابة في `.data/models/ghayl.gguf` ونموذج البحث المتوافق مع E5 في `.data/models/embedding.gguf` بعد مراجعة تراخيصهما وضبط عدد أبعاد البحث. إذا كنت ترقي من نموذج سابق، انقل ملفي GGUF القديمين إلى اسمي احتفاظ قبل إعادة التحضير؛ يحافظ السكربت عليهما عند اختلاف البصمة ولا يستبدلهما بصمت. يحتاج تغيير عائلة نموذج البحث إلى تكييف عميل التضمين، وليس تبديل الملف وحده.

| الوجهة | العنوان |
| --- | --- |
| واجهة المستخدم | http://localhost:5174 |
| API | http://localhost:8080 |
| فحص حياة الخادم | http://localhost:8080/health/live |
| البريد التجريبي المحلي | http://localhost:8025 |
| قاعدة البيانات والنموذج | داخل شبكة الحاويات؛ غير منشورين على المضيف |

الدخول التجريبي: المؤسسة `acme`، المستخدم `admin@acme.com`، كلمة المرور من قيمة `DEMO_PASSWORD` في الملف الخاص. يوجد أيضًا `globex / admin@globex.com` للاختبارات. هذه حسابات تهيئة تجريبية وليست بيانات مستخدمين حقيقيين. لا تنشر ملف البيئة في Git أو ترسله للآخرين.

الأبواب المنشورة مربوطة بـ `127.0.0.1`؛ الرابط متاح على الجهاز نفسه، وليس رابط موقع عام أو خدمة سحابية.

```bash
# إيقاف الخدمات مع الحفاظ على البيانات:
docker compose --env-file deploy/local/.env -f deploy/local/compose.yml down
```

**حالة التحقق:** أُعد هذا المسار كحزمة تشغيل، لكن محرك Docker غير متاح في بيئة التنفيذ الحالية، ولذلك لا ندعي تنفيذ صورة Compose. المسار الذي اختبرناه فعليًا هو الخدمات الأصلية أدناه؛ نتائج كل مسار في [تقرير التحقق](docs/validation.md).

## 2. التشغيل الأصلي

المتطلبات: .NET SDK 11.0.100 أو رقعة متوافقة، Node/npm (أجري بناء الواجهة على Node 24.22.3)، PostgreSQL 18.7، Python 3، ونسخة llama-server المناسبة لنظامك. نفذنا التحقق على Linux x86_64. نسخ Windows/macOS وGPU لم تختبر هنا.

1. جهز PostgreSQL وقاعدة خاصة بهذا التطبيق، مثل `ghaylai`، ودورًا له صلاحية ترحيل المخطط. لا تستعمل قاعدة إنتاجية لتشغيل بيانات الاختبار.
2. اضبط متغير البيئة `DatabaseOptions__ConnectionString` محليًا بما يتضمن الخادم واسم القاعدة والدور وكلمة مروره. لا تضع السر في ملف متعقب. صيغة المتغير: `Host=...;Port=5432;Database=ghaylai;Username=...;Password=...`.
3. شغّل `python3 scripts/prepare-local.py` لتجهيز إعدادات التشغيل والنموذج.
4. نزّل llama.cpp من [المصدر الرسمي](https://github.com/ggml-org/llama.cpp/releases). البناء الثنائي المختبر هنا `b12977`، وهو عند الالتزام نفسه لإصدار `v1.1.1` المستقر. سجلنا اسم الملف وبصمته تحديدًا لإعادة الاختبار.
5. شغل:

```bash
python3 scripts/run-native.py --llama-server /absolute/path/to/llama-server --seed-demo
```

ينفذ المشغل استعادة وبناء API وDbMigrator، ويثبت تبعيات الواجهة عند الحاجة، ويرحل قاعدة البيانات، ثم يشغل النموذج والخادم والواجهة. يسجل مخرجات الخدمات محليًا داخل `.data/logs`. استخدام `--seed-demo` صريح لأنه ينشئ حسابات وبيانات اصطناعية؛ بدونه يشغل `apply --seed` لتهيئة الأساس فقط. بعد البناء الأول يمكن تمرير `--no-build`.

في هذا المسار API على `http://127.0.0.1:5080`، والواجهة على `http://localhost:5174`، ونموذج الإجابة على `http://127.0.0.1:8099/v1`، ونموذج البحث على `http://127.0.0.1:8100/v1`. يحتاج بدء التشغيل الدلالي الافتراضي ملفي النموذج. يمكن اختيار `--retrieval-mode lexical` لتشغيل البحث بالكلمات دون خدمة التضمين. تحتاج إجراءات البريد إلى ملتقط SMTP محلي على 1025، أو إعداد مؤسسي يختاره المشغل. لا يحتاج رفع المستندات والبحث والتوليد إرسال رسائل بريد.

### تشغيل كل جزء يدويًا

```bash
export DOTNET_ENVIRONMENT=Development
dotnet restore src/Host/GhaylAI.Api/GhaylAI.Api.csproj --configfile NuGet.Config
dotnet build src/Host/GhaylAI.Api/GhaylAI.Api.csproj --no-restore
dotnet run --project src/Host/GhaylAI.DbMigrator -- seed-demo
```

شغل llama-server بهذا الشكل مع مسار نموذجك:

```bash
llama-server -m .data/models/ghayl.gguf --host 127.0.0.1 --port 8099 --alias ghayl-local -c 8192 -t 4 -np 1 --no-webui --chat-template-kwargs '{"enable_thinking":false}'
```

النموذج المختار يعمل بوضع non-thinking أصلًا؛ يبقى خيار القالب متوافقًا مع نماذج Qwen3 الأخرى التي تختارها محليًا. راجع قالب الدردشة إذا غيرت عائلة النموذج. يستخدم عميل غيل مخطط JSON ملزمًا لحقول الرد؛ يجب أن تدعم الخدمة المحلية structured outputs.

وشغل نموذج البحث في عملية ثانية:

```bash
llama-server -m .data/models/embedding.gguf --host 127.0.0.1 --port 8100 --alias ghayl-embed --embedding --pooling mean -c 512 -b 512 -ub 512 -t 2 -np 1 --no-webui
```

يطبق الخادم صلاحيات المجموعة والمؤسسة وإصدار المستند قبل قراءة نصوص المرشحين، ثم يبحث فيها. البحث الدلالي يستخدم المعنى عبر العربية والإنجليزية؛ والهجين يضيف وزنًا محدودًا للتطابق اللفظي. إذا تعطلت خدمة التضمين يظهر خطأ واضح؛ يمكن للمستخدم اختيار البحث بالكلمات صراحةً. التخزين المتجهي المؤقت في ذاكرة الخادم، ويعاد بناؤه بعد إعادة التشغيل؛ لا توجد قاعدة pgvector في هذه النسخة.

## 3. أول رحلة في التطبيق

أنشئ مجموعة خاصة، ثم ارفع مستند TXT أو Markdown أو DOCX أو PDF نصيًا. افتح «اسأل غيل»، وحدد المجموعة، ثم اسأل سؤالًا واضحًا تدعمه الوثيقة. افتح الاستشهاد للتحقق من الصفحة/القسم والإصدار. للتلخيص أو الاستخراج اختر مستندًا محددًا. يمكنك إضافة أعضاء للمجموعة، أو مشاركتها مع المؤسسة؛ المشاركة المؤسسية الحالية ليست اعتمادًا رسميًا للمحتوى من مراجع.

المستندات الممسوحة لا تعالج بـOCR في هذه النسخة. نص المصدر المستخرج محفوظ في القاعدة؛ الملف الثنائي الأصلي غير محفوظ بواسطة Knowledge. عند تعطل النموذج يظل البحث متاحًا ويظهر أن التوليد غير متاح.

## 4. إعدادات مهمة

| المفتاح | الدور |
| --- | --- |
| `Knowledge:Generation:Endpoint` | عنوان خدمة النموذج؛ loopback افتراضيًا. |
| `Knowledge:Generation:Model` | اسم النموذج المعلن في الخدمة، افتراضيًا `ghayl-local`. |
| `Knowledge:Generation:AllowRemoteEndpoint` | لا يفعل إلا لعنوان يديره مسؤول المؤسسة؛ Compose يفعله لاسم الخدمة الداخلية `model`. |
| `Knowledge:Generation:TimeoutSeconds` | مهلة التوليد، افتراضيًا 120 ثانية. |
| `Knowledge:Retrieval:Mode` | `semantic` افتراضيًا في تشغيل غيل AI؛ يدعم أيضًا `hybrid` و`lexical`. |
| `Knowledge:Retrieval:MaxSemanticCandidates` | سقف المرشحين المصرح بهم للبحث الدلالي؛ 2000 افتراضيًا. |
| `Knowledge:Embedding:Endpoint` | خدمة E5 المحلية؛ `http://127.0.0.1:8100/v1` في المسار الأصلي. |
| `Knowledge:Embedding:Dimensions` | `768` للنموذج المثبت؛ عند اختيار E5-small استخدم `384` ومرر `--embedding-dimensions 384` للمشغل الأصلي. |
| `Knowledge:Embedding:AllowRemoteEndpoint` | محظور افتراضيًا؛ تفعله Compose للاسم الداخلي `embedding` فقط. |
| `Knowledge:MaxUploadBytes` | سقف رفع الملف؛ 8 MiB افتراضيًا. |
| `TenantLifecycle:EnforceExpiration` | `false` في الوضع المجاني؛ يبقى تعطيل المؤسسة صراحة فعالًا. |
| `QuotaOptions:Enabled` | معطل في هذا التوزيع؛ لا حصص اشتراك مدفوعة. |
| `OpenTelemetryOptions:Exporter:Otlp:Enabled` | تصدير المراقبة الخارجي معطل افتراضيًا. |

لا تقبل واجهة المستخدم عنوان نموذج من المستخدم النهائي. الإعداد محصور في تكوين الخادم، والتحويلات HTTP معطلة على عميل النموذج.

## 5. التحقق وإعادة التشغيل

```bash
dotnet test src/Tests/Knowledge.Tests/Knowledge.Tests.csproj
cd clients/dashboard
npm ci
npm run build
npm run test:e2e -- tests/knowledge
```

اختبارات عقد الواجهة تستخدم محاكاة API. الاختبار الحي هو `npm run test:live` ويتطلب الخدمات الفعلية وحسابًا تجريبيًا ومتغيرات البيئة الموثقة في [docs/frontend.md](docs/frontend.md).

سكربت `validation/knowledge_api_acceptance.py` ينشئ بيانات اصطناعية ويختبر API والتوليد. يحتاج متغير `GHAYL_AI_TEST_ALLOW_MUTATIONS=1` وقاعدة محلية قابلة للاختبار وكلمة مرور مسؤول من البيئة. لا تشغله على بيانات مؤسسة حقيقية. المخرجات تميز مؤشرات الاسترجاع والاستشهاد والامتناع عن مراجعة صحة الإجابات يدويًا.

```bash
python3 validation/knowledge_api_acceptance.py --generation full --retrieval-mode semantic --compare-retrieval
```

لجمع PostgreSQL والنموذجين والخادم والتقييم والمتصفح في جلسة واحدة، استخدم `validation/run_native_suite.py --help`. يحتاج مسارات أدواتك ونماذجك، ويهيئ قاعدة اختبار خاصة داخل `.data/acceptance`، ويتحقق من الترحيل وإعادته، ثم يوقف خدمات الاختبار عند الانتهاء. يمكن تمرير `--fresh-database` لتخصيص قاعدة جديدة لكل تشغيل، خصوصًا بعد إيقاف اختبار سابق. هذا مسار تحقق محلي، وليس خدمة مستضافة للمستخدمين.

## 6. الانتقال إلى تشغيل مؤسسي

التكوين المحلي يهدف إلى مراجعة النسخة. قبل استخدامها مع مستندات المؤسسة الفعلية، يجهز مسؤول التشغيل TLS ونسخ PostgreSQL الاحتياطية واختبار استعادتها وأسرارًا مستقلة وحسابات حقيقية وحدود موارد وشبكة داخلية ومراقبة. اختيار نموذج أكبر وقياس دقته على مستندات المؤسسة يحتاجان عتادًا مناسبًا؛ لا توجد نتيجة أداء إنتاجية منشورة لهذه النسخة.

ملف `deploy/docker/docker-compose.yml` هو أساس نشر غيل ستاك الموروث ويشمل خدمات إضافية؛ مسار غيل AI المقصود للمعاينة هو `deploy/local/compose.yml`. راجع [القيود](KNOWN-LIMITATIONS.md)، و[الأمان](docs/security-review.md)، و[المكتبات](docs/libraries.md) قبل تغيير مكونات التشغيل.
