# Read a citation in context

[العربية](#ar) · [Source approval](source-approval.md) · [OCR](ocr.md)

This guide covers the dashboard built from this revision. The v1.0.0 download predates the context control.

An answer can quote the correct number and still miss an exception in the next paragraph. Check the wording before relying on it.

1. Ask a question in your collection, or use **Search** when generation is offline. Open a source card.
2. Match the title and version to the document you meant to use. The highlighted **Cited passage** comes from the authorized document.
3. Choose **Show surrounding passages**. You can read up to one passage before and one after the citation, in document order. The extra passages are labeled **Context**. They are adjacent text, not additional citations.
4. Look for exceptions, effective dates and conditions. For scanned pages, compare names and numbers with the original. Choose **Show cited passage only** to collapse the context.

For example, a cited clause may allow seven years of retention. If the next passage limits that rule to closed files, a new file needs a different check. Ask a complete follow-up question that includes this condition. Earlier answers do not become evidence for the next question.

## When nothing appears

- A single-passage document has no neighbors. A source opened directly from the library shows its full text.
- When a source changes or access expires, close the drawer and search again. The dashboard checks access on opening, on window focus and every 15 seconds while active. A missing chunk, version mismatch or failed recheck hides the passages. The preview never falls back to another version.
- The drawer uses the sections already returned by the authorized document endpoint. Expanding context requires no new model call or third-party connection.

<a id="ar"></a>

## قراءة الاستشهاد في سياقه

يخص هذا الدليل لوحة التحكم المبنية من هذه المراجعة. يسبق الإصدار المنشور 1.0.0 إضافة زر عرض السياق.

قد تنقل الإجابة رقمًا صحيحًا وتغفل استثناءً في الفقرة التالية. راجع صياغة النص قبل الاعتماد عليه.

1. اطرح سؤالًا ضمن مجموعتك أو استخدم **البحث** عند تعذّر توليد الإجابات. افتح بطاقة المصدر.
2. طابق عنوان المستند وإصداره مع ما تريد مراجعته. يأتي **المقطع المستشهد به** من المستند الذي تحقّق الخادم من حقك في قراءته.
3. اختر **عرض المقاطع المجاورة**. تقرأ مقطعًا واحدًا على الأكثر قبل الاستشهاد وآخر بعده وفق ترتيب المستند. يشير وسم **السياق** إلى نص مجاور لم تستشهد به الإجابة.
4. تحقّق من الاستثناءات وتواريخ السريان والشروط. في الصفحات الممسوحة ضوئيًا، طابق الأسماء والأرقام مع الأصل. اختر **عرض المقطع المستشهد به فقط** لطيّ السياق.

مثلًا، قد يذكر المقطع سبع سنوات للاحتفاظ بالسجلات وتخصّص الفقرة التالية هذه المدة للملفات المغلقة. عند مراجعة ملف جديد أعد طرح السؤال كاملًا مع ذكر الشرط. لا تُستخدم الإجابات السابقة دليلًا للسؤال الجديد.

### إذا لم يظهر النص

- لا يظهر زر السياق لمستند من مقطع واحد. عند فتح المستند من المكتبة مباشرةً يظهر النص الكامل.
- إذا تغيّر المصدر أو انتهت صلاحية الوصول فأغلق اللوحة وابحث مجددًا. تتحقّق اللوحة من الوصول عند الفتح والعودة للنافذة وكل 15 ثانية أثناء نشاطها. تختفي المقاطع إذا غاب المقطع المطلوب أو تغيّر الإصدار أو فشل التحقق، دون عرض نسخة أخرى مكانه.
- تستخدم اللوحة المقاطع التي أعادها الخادم بعد التحقق من الصلاحية. لا يتطلب عرض السياق استدعاء النموذج أو الاتصال بخدمة خارجية.
