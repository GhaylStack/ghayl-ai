# Ghayl AI 1.0.0 · نطاق الدعم والتحقق

[العربية](../START-HERE.md) · [English](../START-HERE.en.md) · [Change history](../CHANGELOG.md)

## Local runtime · التشغيل المحلي

The target is the source-based Linux x86-64 installation. The measured environment used .NET SDK 11.0.101, PostgreSQL 18.7 and llama.cpp b12977. The dashboard build used Node 24.22.3 on Windows. A Quadro P1000 with 4 GiB VRAM ran Qwen3.5-4B Q4_K_M with 99 layers requested, an 8,192-token context, Q8 KV cache and one slot. CPU embeddings used Qwen3 Embedding 0.6B Q8_0 with 1,024 dimensions. The model timeout was 120 seconds. These are observations on one host. No minimum processor, RAM, GPU or concurrency guarantee is inferred.

تخص القياسات مسار Linux x86-64 المحلي. بُنيت الواجهة على Windows. استُخدمت بطاقة Quadro P1000 بذاكرة 4 غيغابايت ثنائية للتوليد مع طلب واحد وسياق 8192 رمزًا ومهلة 120 ثانية. عمل التضمين على المعالج المركزي. لا تحدد هذه القياسات حدًا أدنى للأجهزة أو قدرة خدمة طلبات متزامنة.

## Application and service checks · التطبيق والخدمات

- **Retrieval and answers.** The initial 4B run at `bf3052e` delivered 50/50 requests. Retrieval found the required source in 40/40 top-five results. Independent review found 25/40 complete grounded answers and 9/10 correct refusals. Median generation request time was 23.218 seconds and p95 was 32.002 seconds. The earlier 22 timeouts were absent with full offload in an isolated window. These are historical results, before the change to preserve complete provisions.
- **الاسترجاع والتوليد.** في القياس السابق استُرجعت المصادر المطلوبة في 40 من 40، واكتمل 50 طلبًا من 50. استوفت 25 إجابة فقط شروط الدقة والتوثيق، وصحّت 9 امتناعات من 10. عولجت المهلات في تلك الجولة وبقي نقص الحقائق سببًا لتصحيح سلوك التوليد.
- **UI.** Windows TypeScript, lint on the affected files and Vite production build passed. Edge passed 32 of 33 mocked cases on `035e3bf`. The remaining chat assertion passed after the test-only selector correction in `ad9b3fd` against the same bundle.
- **الواجهة.** اجتاز البناء على Windows اختبارات الأنواع والبناء وفحص الملفات المتأثرة. نجحت 33 حالة في Edge بعد تصحيح محدد واحد، باستخدام واجهات محاكاة.
- **Media.** Tesseract and Poppler are optional. Earlier live checks covered printed Arabic and English and scanned PDF pages. Whisper base word error rates on two short English AMI excerpts were 4.11% and 42.62%. Arabic dialects and mixed speech had high error rates. Review timestamps and text before use. The optional translation pilot failed semantic review on three clips and remains disabled.
- **الوسائط.** سبق اختبار OCR للعربية والإنجليزية وصفحات PDF الممسوحة. تباينت أخطاء تفريغ مقطعين إنجليزيين من AMI بين 4.11% و42.62% وارتفعت في اللهجات والكلام المختلط. راجع النص والتوقيت. أخفق اختبار الترجمة الدلالية في المقاطع الثلاثة، وتظل الترجمة معطلة.

## Deferred due to unavailable environment · مؤجل بسبب عدم توفر البيئة

| Coverage | Support limit · حدود الدعم |
| --- | --- |
| SharePoint, Drive, mail, ERP | No account access. Synthetic interfaces only. Supply an approved test tenant, read-only scope, provider and API version, and a secret store before live qualification. لا اتصال بحسابات حقيقية. يلزم تحديد البيئة ونطاق القراءة ونظام ERP وإصداره وضبط الأسرار خارج المشروع. |
| Other hosts | Full native Windows and macOS, other GPUs and large-model capacity remain unverified. لم يُعتمد تشغيل الخادم الكامل على Windows أو macOS أو عتاد إضافي. |
| Speech | No representative multi-speaker Arabic meeting set with overlap and reviewed time-aligned transcripts. يلزم تسجيل مأذون متعدد المتحدثين باللهجات المستهدفة وتفريغ مرجعي مؤقت. |
| Hosted checks | No dedicated private runner. Local evidence is separate from GitHub Actions. لا توجد نتيجة CI مستضافة. |

## Release policy · سياسة الإصدار

The fixed real-API check requires 50/50 delivered, at least 36/40 complete answers with supported citations, at least 9/10 correct abstentions and zero access, citation-integrity or cleanup errors. Preserve source and model identity. Reuse evidence only when relevant bytes, configuration and environment match. A reproducible failure in installation, operation, authorization or data integrity remains a blocker. Unavailable additional environments limit claims. Marketing materials and capture counts do not determine application acceptance.

يتطلب التحقق الفعلي اكتمال الطلبات الخمسين و36 إجابة صحيحة موثقة من 40 على الأقل و9 امتناعات صحيحة من 10 على الأقل وصفر أخطاء وصول واستشهاد وتنظيف. تُحفظ نتائج المحاولات السابقة، وتُعاد الاختبارات المتأثرة بالتغيير. لا يُؤجّل عطل وقع بالفعل بسبب نقص بيئة أخرى. لا يتوقف قبول التطبيق على عدد التسجيلات أو اكتمال مواد العرض.
