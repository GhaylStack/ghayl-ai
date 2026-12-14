# Find a decision in a transcript

[العربية](#ar) · [Meeting setup](meetings.md) · [Read a citation in context](citation-context.md)

This guide covers the dashboard built from this revision. The v1.0.0 download predates this reader.

## Check a commitment

1. Open **Meetings** and choose a collection you manage. Enter the title and select a recording you have permission to process. Choose **Transcribe and save**. If transcription is unavailable, check the local Whisper setup before uploading. Searching a saved text works even when answer generation is offline.
2. In **Transcript and next steps**, enter a word or a displayed time in **Find words or a timestamp**. Try `Thursday` to check what the team agreed to deliver. A question about a deadline and a promise to meet it can contain the same word.
3. Use the up and down buttons, or press **Enter** for the next match and **Shift + Enter** for the previous one. Navigation wraps around. The marked passage appears with up to one passage on either side. Read those lines to see whether the team promised a draft or a final version.
4. Press **Esc** in the search field or select **Clear search** to return to the full text. Verify names, dates and figures against the original recording before using the minutes. The reader shows text, with no audio playback or speaker identification.

## What the reader checks

- **Scope** covers the displayed document right after saving. To revisit an older meeting, find its saved document in the knowledge library.
- **Matching** requires every term in the same passage, including its heading. Word order and English case are ignored. Try `draft 01:14` or `مسودة ٠١:١٤`. A time matches printed digits and can match several timestamps. It does not locate every interval containing that second.
- **Arabic search** ignores vowel signs and tatweel, folds common forms of alif and accepts `٠١٢`, `۰۱۲` or `012`. The visible source stays intact. For an English translation, search the English words saved in the document.
- **Access** depends on the saved revision. The browser searches the retrieved passages in memory. Typing sends no search request and adds nothing to the address bar. The dashboard separately rechecks the saved revision while the page is active, at 30-second intervals and on refresh. A failed check or a different collection, document or revision hides the text and related actions. Check connectivity and permissions before refreshing. If the document has been replaced, open the current version in the library.

<a id="ar"></a>

## البحث عن قرار في تفريغ اجتماع

يخصّ هذا الدليل لوحة التحكم المبنية من الشفرة المصدرية لهذه المراجعة. أُضيف البحث داخل التفريغ بعد الإصدار المنشور 1.0.0.

### كيف تتحقّق مما اتفق عليه الفريق؟

1. افتح **الاجتماعات** واختر مجموعة تديرها. أدخل العنوان واختر تسجيلًا لديك إذن بمعالجته. اضغط **تفريغ التسجيل وحفظه**. إذا تعذّر التفريغ، راجع [إعداد Whisper المحلي](meetings.md) قبل الرفع. يمكنك البحث داخل النص المحفوظ حتى عند توقّف نموذج الإجابات.
2. اكتب كلمة أو توقيتًا في حقل **ابحث بكلمات أو بتوقيت**. جرّب «الخميس» لمراجعة موعد التسليم. قد ترد الكلمة في سؤال عن الموعد وفي تعهّد بالتسليم.
3. انتقل بين النتائج بالسهمين أو اضغط **Enter** للمقطع التالي و**Shift + Enter** للسابق. تعود إلى أول نتيجة بعد الأخيرة. يظهر المقطع المطابق مع المقطع الذي يسبقه والذي يليه إن وُجدا. اقرأ السياق لتعرف هل اتفق الفريق على تسليم مسوّدة أم نسخة نهائية.
4. اضغط **Esc** داخل الحقل أو اختر **مسح البحث** لعرض النص كاملًا. طابق الأسماء والأرقام والمواعيد مع التسجيل الأصلي قبل اعتماد المحضر. يعرض القارئ النص دون تشغيل الصوت أو تحديد هوية المتحدثين.

### ما الذي يطابقه البحث؟

- يشمل البحث المستند المعروض بعد الحفظ. للرجوع إلى اجتماع سابق، افتح مستنده في مكتبة المعرفة.
- يجب أن يجد البحث جميع الكلمات في المقطع نفسه بما فيه عنوانه، بأي ترتيب. جرّب «مسودة ٠١:١٤». يُطابق البحث الأرقام المكتوبة في التوقيت، وقد يعرض أكثر من نتيجة. قد يقع الوقت المطلوب بين بداية المقطع ونهايته دون أن يظهر في النص.
- يتجاهل البحث التشكيل والتطويل، ويوحّد صور الألف الشائعة، ويقبل ٠١٢ و۰۱۲ و012، دون تعديل النص المعروض. إذا حفظت ترجمة إنجليزية، فاستخدم كلماتها الإنجليزية.
- يبحث المتصفّح في ذاكرته دون إرسال كلمات البحث أو إضافتها إلى العنوان. تتحقّق لوحة التحكم من الإصدار المحفوظ كل ٣٠ ثانية أثناء نشاط الصفحة وعند طلب التحديث. إذا تعذّر التحقّق أو اختلفت المجموعة أو المستند أو الإصدار، يُحجب النص والإجراءات المرتبطة به. تحقّق من الاتصال والصلاحيات ثم اطلب التحديث. إذا استُبدل المستند، فافتح الإصدار الحالي من المكتبة.
