# تشغيل غيل AI

الإصدار `0.1.0-preview.1` تطبيق مستقل. لا تحتاج تثبيت غيل ستاك قبله. المستودع خاص؛ يلزم حساب GitHub مخول لنسخه.

## 1. المسار السهل: معاينة محلية بالحاويات

المتطلبات: Linux x86_64، Python 3، ومحرك حاويات محلي مع Compose. يمكن استخدام Docker Engine المجاني على Linux؛ لا تفترض أن ترخيص Docker Desktop مجاني لكل مؤسسة.

```bash
git clone https://github.com/GhaylStack/ghayl-ai.git
cd ghayl-ai
python3 scripts/prepare-local.py
docker compose --env-file deploy/local/.env -f deploy/local/compose.yml up --build -d
docker compose --env-file deploy/local/.env -f deploy/local/compose.yml ps
```

يشكل الملف المرفق PostgreSQL وllama.cpp وAPI وDashboard وMailpit، ثم يشغل تهيئة بيانات تجريبية صريحة. لا يتصل بمزود ذكاء اصطناعي خارجي. ينزل الأمر الأول نموذج Qwen3 1.7B Q4_K_M (قرابة 1.2 جيجابايت) من مراجعة محددة ويتحقق من SHA-256 قبل استخدامه. تحتاج مرحلة التثبيت والبناء الأولى إلى الإنترنت.

يكتب التحضير كلمات مرور عشوائية في `deploy/local/.env` بصلاحية ملف خاصة عندما يدعمها النظام. لا يستبدل إعدادات أو نموذجًا موجودًا بصمت. للاحتفاظ بنموذج آخر استخدم `--skip-model` وضع ملفه في `.data/models/ghayl.gguf` بعد مراجعة ترخيصه.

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

في هذا المسار API على `http://127.0.0.1:5080`، والواجهة على `http://localhost:5174`، والنموذج على `http://127.0.0.1:8099/v1`. تحتاج إجراءات البريد إلى ملتقط SMTP محلي على 1025، أو إعداد مؤسسي يختاره المشغل. لا يحتاج رفع المستندات والبحث والتوليد إرسال رسائل بريد.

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

تعطيل تفكير Qwen3 هنا يضمن أن ميزانية المخرجات تستخدم للإجابة المنظمة. هذا اختيار خاص بالنموذج المختبر؛ راجع قالب الدردشة إذا غيرت النموذج.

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

## 6. الانتقال إلى تشغيل مؤسسي

التكوين المحلي يهدف إلى مراجعة النسخة. قبل استخدامها مع مستندات المؤسسة الفعلية، يجهز مسؤول التشغيل TLS ونسخ PostgreSQL الاحتياطية واختبار استعادتها وأسرارًا مستقلة وحسابات حقيقية وحدود موارد وشبكة داخلية ومراقبة. اختيار نموذج أكبر وقياس دقته على مستندات المؤسسة يحتاجان عتادًا مناسبًا؛ لا توجد نتيجة أداء إنتاجية منشورة لهذه النسخة.

ملف `deploy/docker/docker-compose.yml` هو أساس نشر غيل ستاك الموروث ويشمل خدمات إضافية؛ مسار غيل AI المقصود للمعاينة هو `deploy/local/compose.yml`. راجع [القيود](KNOWN-LIMITATIONS.md)، و[الأمان](docs/security-review.md)، و[المكتبات](docs/libraries.md) قبل تغيير مكونات التشغيل.
