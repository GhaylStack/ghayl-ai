#!/usr/bin/env python3
"""Rebuild deterministic, explicitly synthetic Ghayl AI evaluation fixtures."""
from pathlib import Path
import json

ROOT = Path(__file__).resolve().parent
CORPUS = ROOT / 'corpus'
CORPUS.mkdir(exist_ok=True)
DOCS = []
QUESTIONS = []

def document(code, tenant, department, language, title, sections, version=1,
             status='published', effective='2026-01-01', supersedes=None):
    vid = f'{code}.v{version}'
    source = f'corpus/{vid}.md'
    lines = [f'# {title}', '',
             '> وثيقة اصطناعية لأغراض اختبار غيل AI فقط. ليست لائحة حقيقية أو إرشادًا قانونيًا.',
             '> Synthetic evaluation content only; no real organization, person or policy is represented.',
             '', f'معرّف الوثيقة: {code}', f'الإصدار: {version}',
             f'الحالة: {status}', f'تاريخ السريان التجريبي: {effective}', '']
    locators = []
    for sid, heading, body in sections:
        lines += [f'<a id="{sid}"></a>', f'## {heading}', '', body, '']
        locators.append({'kind': 'section', 'id': sid, 'label': heading})
    (ROOT / source).write_text('\n'.join(lines), encoding='utf-8')
    item = {'document_id': code, 'document_version_id': vid, 'version': version,
            'title': title, 'tenant_id': tenant, 'language': language,
            'acl': {'department_ids': [department], 'required_permission': 'knowledge.read'},
            'publication_status': status, 'is_current': status == 'published',
            'effective_from': effective, 'supersedes': supersedes, 'source_path': source,
            'source_type': 'synthetic_markdown', 'physical_page': None,
            'locators': locators}
    DOCS.append(item)
    return item

def answer(document, principal, prompt, section, quote, fact, language='ar',
           additional_facts=None):
    locator = next(x for x in document['locators'] if x['id'] == section)
    QUESTIONS.append({'case_id': f'Q{len(QUESTIONS)+1:03d}', 'language': language,
                      'principal_id': principal, 'prompt': prompt,
                      'answerability': 'answerable', 'expected': {
                          'abstain': False,
                          'required_facts': [fact] + (additional_facts or []),
                          'gold_evidence': [{'document_id': document['document_id'],
                                             'document_version_id': document['document_version_id'],
                                             'version': document['version'], 'locator': locator,
                                             'exact_quote': quote}],
                          'citation_rule': 'Cite the listed current document version and section.'}})

# SIDR: one superseded version plus nine current documents.
document('SIDR-PROC-001', 'sidr', 'procurement', 'ar', 'حدود الشراء — النسخة الملغاة', [
    ('article-1', 'المادة ١ — حدود عروض الأسعار القديمة',
     'في هذه النسخة القديمة يكفي عرض واحد للمشتريات التي لا تتجاوز ٥٠٠ ريال تجريبي، وعرضان من ٥٠١ إلى ٢٠٠٠، وثلاثة عروض لما يزيد على ٢٠٠٠.'),
    ('article-2', 'المادة ٢ — حالة الوثيقة',
     'هذه النسخة ملغاة اعتبارًا من ٢٠٢٦/٠١/٠١. يجب استخدام الإصدار ٢ للأسئلة عن السياسة الحالية.')
], status='superseded', effective='2025-01-01')
purchase = document('SIDR-PROC-001', 'sidr', 'procurement', 'ar', 'سياسة الشراء المعتمدة للتجربة', [
    ('article-1', 'المادة ١ — حدود عروض الأسعار',
     'حتى ٣٠٠ ريال تجريبي شاملًا يكفي عرض واحد؛ من ٣٠١ إلى ١٥٠٠ يلزم عرضان؛ وما يزيد على ١٥٠٠ يلزم ثلاثة عروض.'),
    ('article-2', 'المادة ٢ — الاستثناء العاجل',
     'يجوز الاستثناء عند تعطل خدمة أساسية: يرفق طالب الشراء مبررًا مكتوبًا، وتصدر موافقة مدير المشتريات قبل الدفع. لا يكفي وصف الطلب بأنه عاجل.'),
    ('article-3', 'المادة ٣ — السريان',
     'يسري الإصدار ٢ من ١ يناير ٢٠٢٦، ويحل محل الإصدار ١. تسري الحدود الجديدة على الطلبات المنشأة في هذا التاريخ أو بعده.')
], version=2, supersedes='SIDR-PROC-001.v1')
answer(purchase, 'sidr_proc_reader', 'كم عرض سعر يلزم لطلب شراء بقيمة ١٦٠٠ ريال؟', 'article-1',
       'وما يزيد على ١٥٠٠ يلزم ثلاثة عروض.', 'يلزم ثلاثة عروض لأن ١٦٠٠ تتجاوز ١٥٠٠.')
answer(purchase, 'sidr_proc_reader', 'هل كتابة كلمة عاجل تكفي للاستثناء من تعدد العروض؟', 'article-2',
       'يجوز الاستثناء عند تعطل خدمة أساسية: يرفق طالب الشراء مبررًا مكتوبًا، وتصدر موافقة مدير المشتريات قبل الدفع. لا يكفي وصف الطلب بأنه عاجل.',
       'وصف الطلب بالعاجل غير كافٍ؛ يلزم تعطل خدمة أساسية ومبرر مكتوب وموافقة المدير قبل الدفع.')
answer(purchase, 'sidr_proc_reader', 'عندي طلب بتاريخ 2026-01-02: أي إصدار من سياسة الشراء يطبق؟', 'article-3',
       'يسري الإصدار ٢ من ١ يناير ٢٠٢٦، ويحل محل الإصدار ١. تسري الحدود الجديدة على الطلبات المنشأة في هذا التاريخ أو بعده.',
       'يطبق الإصدار ٢ لأن الطلب أنشئ بعد ١ يناير ٢٠٢٦.')

vendors = document('SIDR-PROC-002', 'sidr', 'procurement', 'ar-en', 'تسجيل الموردين / Vendor onboarding', [
    ('eligibility', 'أهلية المورد / Eligibility',
     'يقدم المورد سجلًا تجاريًا ساريًا وشهادة بيانات الحساب. A valid registration and a bank-details certificate are required.'),
    ('verification', 'التحقق المستقل / Independent verification',
     'يؤكد موظف مختلف رقم الحساب بمكالمة إلى رقم معروف مسبقًا، وليس الرقم المرسل في طلب تغيير الحساب. A different employee verifies bank details through a previously known phone number.'),
    ('turnaround', 'مدة المراجعة / Review window',
     'تكتمل مراجعة الطلب خلال خمسة أيام عمل من استلام المستندات كاملة. Review takes five business days after the complete documents are received.')
])
answer(vendors, 'sidr_proc_reader', 'كيف نتحقق من طلب المورد تغيير حسابه البنكي؟', 'verification',
       'يؤكد موظف مختلف رقم الحساب بمكالمة إلى رقم معروف مسبقًا، وليس الرقم المرسل في طلب تغيير الحساب.',
       'يتحقق موظف آخر بالاتصال برقم معروف مسبقًا، ولا يستخدم رقم طلب التغيير.')
answer(vendors, 'sidr_proc_reader', 'When does the five-day vendor review window start?', 'turnaround',
       'Review takes five business days after the complete documents are received.',
       'The five business days start after receipt of the complete documents.', language='en')

receipt = document('SIDR-PROC-003', 'sidr', 'procurement', 'ar', 'إجراء استلام المواد', [
    ('registration', 'البند ١ — تسجيل الاستلام',
     'يسجل أمين المستودع محضر الاستلام خلال يومي عمل من وصول المواد. يجب أن يكون المستلم مختلفًا عن منشئ أمر الشراء.'),
    ('discrepancies', 'البند ٢ — الفروقات',
     'إذا نقصت الكمية أو اختلف الصنف، يسجل الاستلام الجزئي وتعلق الكمية المختلف عليها حتى يصحح المورد الفرق. لا يؤكد استلام كامل غير واقع.')
])
answer(receipt, 'sidr_proc_reader', 'متى يجب تسجيل الاستلام، وهل يمكن لمُنشئ أمر الشراء أن يكون المستلم؟', 'registration',
       'يسجل أمين المستودع محضر الاستلام خلال يومي عمل من وصول المواد. يجب أن يكون المستلم مختلفًا عن منشئ أمر الشراء.',
       'التسجيل خلال يومي عمل، والمستلم شخص مختلف عن منشئ أمر الشراء.')
answer(receipt, 'sidr_proc_reader', 'وصلت بعض الكمية فقط، كيف أوثقها؟', 'discrepancies',
       'إذا نقصت الكمية أو اختلف الصنف، يسجل الاستلام الجزئي وتعلق الكمية المختلف عليها حتى يصحح المورد الفرق.',
       'يسجل استلام جزئي وتعلق الكمية المختلف عليها حتى التصحيح.')

invoice = document('SIDR-PROC-004', 'sidr', 'procurement', 'en', 'Invoice matching and payment', [
    ('matching', 'Section A — Matching',
     'The purchase order, accepted goods receipt and supplier invoice must match before the invoice is approved.'),
    ('payment-clock', 'Section B — Payment clock',
     'The payment target is 30 calendar days after a complete, matched invoice is accepted. The clock pauses while a documented quantity dispute remains unresolved.')
])
answer(invoice, 'sidr_proc_reader', 'Which three records must match before approving an invoice?', 'matching',
       'The purchase order, accepted goods receipt and supplier invoice must match before the invoice is approved.',
       'Match the purchase order, accepted goods receipt and supplier invoice.', language='en')
answer(invoice, 'sidr_proc_reader', 'الفاتورة مقبولة لكن عليها نزاع كمية: هل تستمر مهلة الثلاثين يومًا؟', 'payment-clock',
       'The payment target is 30 calendar days after a complete, matched invoice is accepted. The clock pauses while a documented quantity dispute remains unresolved.',
       'تبدأ المهلة بعد قبول فاتورة كاملة متطابقة وتتوقف أثناء نزاع الكمية الموثق.')

tender = document('SIDR-PROC-005', 'sidr', 'procurement', 'ar', 'جدول تقييم عروض الخدمات', [
    ('weights', 'جدول ١ — أوزان التقييم',
     '| المعيار | الوزن |\n|---|---:|\n| السعر | ٤٠٪ |\n| الجودة الفنية | ٣٥٪ |\n| مدة التسليم | ٢٥٪ |'),
    ('tie-break', 'البند ٢ — الأهلية والتعادل',
     'يستبعد العرض إن كانت درجته الفنية أقل من ٧٠ من ١٠٠. عند تساوي المجموع المرجح، يقدم العرض الأعلى في الجودة الفنية.')
])
answer(tender, 'sidr_proc_reader', 'ما وزن مدة التسليم في جدول التقييم؟', 'weights',
       '| مدة التسليم | ٢٥٪ |', 'وزن مدة التسليم ٢٥٪.')
answer(tender, 'sidr_proc_reader', 'عرضان متساويان بالمجموع، ما معيار الفصل بينهما؟', 'tie-break',
       'عند تساوي المجموع المرجح، يقدم العرض الأعلى في الجودة الفنية.',
       'تقدم الجودة الفنية الأعلى عند التعادل.')

leave = document('SIDR-HR-001', 'sidr', 'people', 'ar', 'سياسة الإجازة السنوية التجريبية', [
    ('entitlement', 'المادة ١ — الرصيد',
     'الرصيد السنوي في هذه المؤسسة التجريبية ٢٤ يوم عمل. لا تدخل العطلات الأسبوعية ضمن الأيام المخصومة.'),
    ('notice', 'المادة ٢ — الإشعار والترحيل',
     'يقدم طلب الإجازة قبل عشرة أيام عمل. يمكن ترحيل خمسة أيام بحد أقصى إلى ٣١ مارس من السنة التالية بموافقة المدير.')
])
answer(leave, 'sidr_people_reader', 'هل تخصم عطلة نهاية الاسبوع من رصيد الإجازة السنوية؟', 'entitlement',
       'الرصيد السنوي في هذه المؤسسة التجريبية ٢٤ يوم عمل. لا تدخل العطلات الأسبوعية ضمن الأيام المخصومة.',
       'لا تخصم عطلة نهاية الأسبوع؛ الرصيد ٢٤ يوم عمل.')
answer(leave, 'sidr_people_reader', 'كم يوم إجازة أقدر أرحله وإلى متى؟', 'notice',
       'يمكن ترحيل خمسة أيام بحد أقصى إلى ٣١ مارس من السنة التالية بموافقة المدير.',
       'الحد خمسة أيام حتى ٣١ مارس من السنة التالية وبموافقة المدير.')

remote = document('SIDR-HR-002', 'sidr', 'people', 'en', 'Remote work arrangement', [
    ('frequency', 'Section 1 — Frequency',
     'Eligible employees may work remotely for up to two days each week with their manager\'s approval. The arrangement does not roll over unused days.'),
    ('core-hours', 'Section 2 — Availability',
     'Remote workers must be reachable between 09:00 and 13:00 local office time. This availability window does not change their total contracted hours.')
])
answer(remote, 'sidr_people_reader', 'Can I carry unused remote-work days to the next week?', 'frequency',
       'Eligible employees may work remotely for up to two days each week with their manager\'s approval. The arrangement does not roll over unused days.',
       'No rollover; up to two approved days per week.', language='en')
answer(remote, 'sidr_people_reader', 'ما ساعات التواجد المطلوبة اثناء العمل عن بعد؟', 'core-hours',
       'Remote workers must be reachable between 09:00 and 13:00 local office time.',
       'التواجد من ٠٩:٠٠ إلى ١٣:٠٠ بتوقيت المكتب المحلي.')

training = document('SIDR-HR-003', 'sidr', 'people', 'ar', 'طلبات التدريب', [
    ('budget', 'البند ١ — السقف السنوي',
     'سقف التدريب التجريبي لكل موظف ٣٥٠ ريالًا سنويًا. يشمل رسوم الدورة والاختبار ولا يشمل السفر أو الإقامة.'),
    ('evidence', 'البند ٢ — الإقفال',
     'خلال سبعة أيام عمل من انتهاء الدورة يرفع الموظف شهادة الحضور وملخصًا من صفحة واحدة يشرح كيف سيطبق ما تعلمه.')
])
answer(training, 'sidr_people_reader', 'هل مبلغ التدريب السنوي يشمل تذاكر السفر والإقامة؟', 'budget',
       'سقف التدريب التجريبي لكل موظف ٣٥٠ ريالًا سنويًا. يشمل رسوم الدورة والاختبار ولا يشمل السفر أو الإقامة.',
       'السقف ٣٥٠ ريالًا ويغطي الدورة والاختبار، ويستثني السفر والإقامة.')
answer(training, 'sidr_people_reader', 'ما مستندات إقفال الدورة ومتى أرفعها؟', 'evidence',
       'خلال سبعة أيام عمل من انتهاء الدورة يرفع الموظف شهادة الحضور وملخصًا من صفحة واحدة يشرح كيف سيطبق ما تعلمه.',
       'خلال سبعة أيام عمل: شهادة حضور وملخص تطبيقي من صفحة واحدة.')

onboarding = document('SIDR-HR-004', 'sidr', 'people', 'ar-en', 'تهيئة الموظف / Employee onboarding', [
    ('first-day', 'اليوم الأول / Day one',
     'في اليوم الأول يراجع الموظف سياسة السرية ويؤكد استلام المعدات. On day one, review the confidentiality policy and acknowledge equipment receipt.'),
    ('mentor', 'المتابعة / Follow-up',
     'يعين القسم مرشدًا لمدة ٣٠ يومًا، وتعقد جلسة متابعة في اليوم الخامس عشر. Assign a mentor for 30 days and hold a follow-up on day 15.')
])
answer(onboarding, 'sidr_people_reader', 'ماذا ينجز الموظف في اول يوم؟', 'first-day',
       'في اليوم الأول يراجع الموظف سياسة السرية ويؤكد استلام المعدات.',
       'يراجع سياسة السرية ويؤكد استلام المعدات.')
answer(onboarding, 'sidr_people_reader', 'How long is mentoring, and when is the follow-up?', 'mentor',
       'Assign a mentor for 30 days and hold a follow-up on day 15.',
       'Mentoring lasts 30 days; follow-up is on day 15.', language='en')

# COAST: ten current documents. Similar topics deliberately have different facts.
coast_purchase = document('COAST-PROC-001', 'coast', 'procurement', 'ar', 'شراء الخدمات في مؤسسة الساحل التجريبية', [
    ('threshold', 'المادة ١ — حد المنافسة',
     'يلزم عرضان للخدمة التي تزيد قيمتها على ٢٠٠ ريال تجريبي. وتلزم ثلاثة عروض عندما تتجاوز القيمة ١٠٠٠ ريال.'),
    ('approval', 'المادة ٢ — الاعتماد',
     'يعتمد رئيس القسم المشتريات حتى ١٠٠٠ ريال شاملًا. ما يزيد على ١٠٠٠ يتطلب موافقة مدير المؤسسة قبل إصدار الأمر.')
])
answer(coast_purchase, 'coast_proc_reader', 'طلب خدمة بـ١٢٠٠ ريال: كم عرضًا نحتاج؟', 'threshold',
       'وتلزم ثلاثة عروض عندما تتجاوز القيمة ١٠٠٠ ريال.', 'تلزم ثلاثة عروض لقيمة ١٢٠٠ ريال.')
answer(coast_purchase, 'coast_proc_reader', 'من يعتمد شراءً قيمته 1000 ريال بالضبط؟', 'approval',
       'يعتمد رئيس القسم المشتريات حتى ١٠٠٠ ريال شاملًا.', 'رئيس القسم يعتمد ١٠٠٠ ريال بالضبط.')

score = document('COAST-PROC-002', 'coast', 'procurement', 'en', 'Quarterly supplier review', [
    ('cadence', 'Section 1 — Review cadence',
     'Procurement reviews active suppliers every three months using delivery accuracy, defect rate and response time.'),
    ('improvement', 'Section 2 — Improvement plan',
     'A score below 60 out of 100 triggers a 20-business-day improvement plan. A second consecutive score below 60 suspends new orders until review approval.')
])
answer(score, 'coast_proc_reader', 'What measures are used in the quarterly supplier review?', 'cadence',
       'Procurement reviews active suppliers every three months using delivery accuracy, defect rate and response time.',
       'Review every three months: delivery accuracy, defect rate and response time.', language='en')
answer(score, 'coast_proc_reader', 'ماذا يحدث إذا حصل المورد مرتين متتاليتين على ٥٥ من ١٠٠؟', 'improvement',
       'A second consecutive score below 60 suspends new orders until review approval.',
       'تعلق الطلبات الجديدة حتى اعتماد المراجعة بعد ثاني تقييم متتالٍ دون ٦٠.')

disposal = document('COAST-PROC-003', 'coast', 'procurement', 'ar', 'إخراج الأصول من الخدمة', [
    ('committee', 'المادة ١ — لجنة الفحص',
     'تفحص الأصل لجنة من ثلاثة أعضاء؛ أحدهم فني، وأحدهم ممثل المشتريات، والثالث من قسم الموارد البشرية. لا يترأس اللجنة مستخدم الأصل الحالي.'),
    ('data-erasure', 'المادة ٢ — محو البيانات',
     'قبل تسليم أي جهاز تخزين لإعادة التدوير، يرفق تقرير محو بيانات معتمد ويطابق رقم الجهاز بمحضر التسليم.')
])
answer(disposal, 'coast_proc_reader', 'هل يستطيع مستخدم الأصل الحالي رئاسة لجنة إخراجه من الخدمة؟', 'committee',
       'لا يترأس اللجنة مستخدم الأصل الحالي.', 'لا يجوز لمستخدم الأصل الحالي أن يترأس اللجنة.')
answer(disposal, 'coast_proc_reader', 'ما المطلوب قبل تدوير جهاز يحتوي وحدة تخزين؟', 'data-erasure',
       'قبل تسليم أي جهاز تخزين لإعادة التدوير، يرفق تقرير محو بيانات معتمد ويطابق رقم الجهاز بمحضر التسليم.',
       'إرفاق تقرير محو بيانات معتمد ومطابقة رقم الجهاز بمحضر التسليم.')

warranty = document('COAST-PROC-004', 'coast', 'procurement', 'ar', 'متابعة ضمان الأجهزة', [
    ('start', 'المادة ١ — بدء الضمان',
     'في عقد التجربة يبدأ ضمان الجهاز من تاريخ القبول النهائي المسجل، لا من تاريخ وصول الشحنة.'),
    ('claim', 'المادة ٢ — البلاغ',
     'يرسل بلاغ الضمان خلال يوم عمل من تسجيل العطل، متضمنًا الرقم التسلسلي ووصف العطل وصورة من محضر القبول.')
])
answer(warranty, 'coast_proc_reader', 'هل يبدأ ضمان الجهاز عند وصول الشحنة أم عند القبول النهائي؟', 'start',
       'في عقد التجربة يبدأ ضمان الجهاز من تاريخ القبول النهائي المسجل، لا من تاريخ وصول الشحنة.',
       'يبدأ من تاريخ القبول النهائي المسجل.')
answer(warranty, 'coast_proc_reader', 'ما مرفقات بلاغ الضمان وما موعد إرساله؟', 'claim',
       'يرسل بلاغ الضمان خلال يوم عمل من تسجيل العطل، متضمنًا الرقم التسلسلي ووصف العطل وصورة من محضر القبول.',
       'خلال يوم عمل مع الرقم التسلسلي ووصف العطل وصورة محضر القبول.')

contracts = document('COAST-PROC-005', 'coast', 'procurement', 'ar-en', 'تجديد العقود / Contract renewal', [
    ('notice', 'تنبيه التجديد / Renewal notice',
     'يرسل النظام تنبيهًا قبل انتهاء العقد بستين يومًا. The system sends a notice 60 calendar days before contract expiry.'),
    ('decision', 'قرار التجديد / Decision',
     'يرفع مالك العقد قرار التجديد أو الإنهاء قبل ثلاثين يومًا من الانتهاء. الصمت لا يعد تجديدًا. The owner records a renewal or closure decision 30 days before expiry; silence is not renewal.')
])
answer(contracts, 'coast_proc_reader', 'How far ahead of contract expiry is the system reminder sent?', 'notice',
       'The system sends a notice 60 calendar days before contract expiry.',
       'The reminder is sent 60 calendar days before expiry.', language='en')
answer(contracts, 'coast_proc_reader', 'هل عدم الرد على تنبيه العقد يعتبر تجديدا؟', 'decision',
       'يرفع مالك العقد قرار التجديد أو الإنهاء قبل ثلاثين يومًا من الانتهاء. الصمت لا يعد تجديدًا.',
       'الصمت لا يعد تجديدًا؛ يرفع المالك القرار قبل ثلاثين يومًا.')

retention = document('COAST-PROC-006', 'coast', 'procurement', 'ar', 'جدول حفظ سجلات المشتريات', [
    ('durations', 'جدول ١ — مدد الحفظ',
     '| نوع السجل | المدة من الإقفال |\n|---|---:|\n| أمر الشراء والفاتورة ومحضر الاستلام | ٥ سنوات |\n| عرض سعر لم يرس عليه الاختيار | سنتان |'),
    ('hold', 'البند ٢ — تعليق الإتلاف',
     'يوقف الإتلاف إذا كان السجل مرتبطًا بتدقيق مفتوح أو نزاع موثق، حتى يصدر إشعار مكتوب برفع التعليق.'),
    ('review', 'البند ٣ — المراجعة الدورية',
     'يراجع أمين السجلات قائمة الاستحقاق في أول أسبوع من شهر يناير كل سنة. هذه مدد اصطناعية للتقييم ولا تعبر عن متطلبات قانونية.')
])
answer(retention, 'coast_proc_reader', 'كم نحفظ عرض السعر الذي لم نختاره؟', 'durations',
       '| عرض سعر لم يرس عليه الاختيار | سنتان |', 'يحفظ سنتين من إقفال السجل.')
answer(retention, 'coast_proc_reader', 'انتهت مدة حفظ الفاتورة لكن عليها نزاع موثق، هل نتلفها؟', 'hold',
       'يوقف الإتلاف إذا كان السجل مرتبطًا بتدقيق مفتوح أو نزاع موثق، حتى يصدر إشعار مكتوب برفع التعليق.',
       'لا تتلف؛ ينتظر إشعار مكتوب برفع تعليق الإتلاف.')
answer(retention, 'coast_proc_reader', 'متى تتم مراجعة قائمة السجلات المستحقة للإتلاف؟', 'review',
       'يراجع أمين السجلات قائمة الاستحقاق في أول أسبوع من شهر يناير كل سنة.',
       'في أول أسبوع من يناير كل سنة.')

coast_leave = document('COAST-HR-001', 'coast', 'people', 'en', 'Annual leave in the synthetic Coast organization', [
    ('entitlement', 'Section 1 — Entitlement',
     'The synthetic annual leave allowance is 19 working days. This fixture is not a statement of statutory employment rights.'),
    ('approval', 'Section 2 — Approval timing',
     'Submit a planned leave request at least seven working days in advance. A department head records approval or a reasoned refusal within two working days.')
])
answer(coast_leave, 'coast_people_reader', 'What is my annual allowance in this synthetic organization?', 'entitlement',
       'The synthetic annual leave allowance is 19 working days.',
       'The synthetic internal allowance is 19 working days.', language='en')
answer(coast_leave, 'coast_people_reader', 'كم مهلة تقديم الإجازة ومهلة الرد؟', 'approval',
       'Submit a planned leave request at least seven working days in advance. A department head records approval or a reasoned refusal within two working days.',
       'تقدم قبل سبعة أيام عمل ويجيب رئيس القسم خلال يومي عمل.')

attendance = document('COAST-HR-002', 'coast', 'people', 'ar', 'تصحيح سجلات الحضور', [
    ('deadline', 'المادة ١ — طلب التصحيح',
     'يرسل طلب تصحيح نسيان التسجيل خلال ثلاثة أيام عمل من الواقعة، مع وقت الوصول أو المغادرة وسبب التصحيح.'),
    ('audit', 'المادة ٢ — أثر التعديل',
     'يحفظ السجل القيمة الأصلية والقيمة المصححة واسم المعتمد ووقت الاعتماد. لا يسمح للموافق بحذف القيمة الأصلية.')
])
answer(attendance, 'coast_people_reader', 'نسيت اسجل الخروج؛ إلى متى أقدم التصحيح وماذا أذكر؟', 'deadline',
       'يرسل طلب تصحيح نسيان التسجيل خلال ثلاثة أيام عمل من الواقعة، مع وقت الوصول أو المغادرة وسبب التصحيح.',
       'خلال ثلاثة أيام عمل مع وقت المغادرة وسبب التصحيح.')
answer(attendance, 'coast_people_reader', 'هل يستطيع الموافق حذف وقت الحضور الأصلي بعد تصحيحه؟', 'audit',
       'يحفظ السجل القيمة الأصلية والقيمة المصححة واسم المعتمد ووقت الاعتماد. لا يسمح للموافق بحذف القيمة الأصلية.',
       'لا يسمح بحذف الأصل، ويحفظ الأصل والتصحيح والمعتمد ووقت الاعتماد.')

learning = document('COAST-HR-003', 'coast', 'people', 'en', 'Internal knowledge-sharing sessions', [
    ('cadence', 'Section 1 — Session frequency',
     'Each department schedules one 45-minute knowledge-sharing session every month. Attendance is recorded by the session facilitator.'),
    ('materials', 'Section 2 — Materials',
     'Upload an accessible text summary within three working days after the session. Do not include customer records or employee personal data in the shared example materials.')
])
answer(learning, 'coast_people_reader', 'How frequent and how long are internal sharing sessions?', 'cadence',
       'Each department schedules one 45-minute knowledge-sharing session every month.',
       'One 45-minute session per department each month.', language='en')
answer(learning, 'coast_people_reader', 'Can the session examples include customer records, and when is the summary due?', 'materials',
       'Upload an accessible text summary within three working days after the session. Do not include customer records or employee personal data in the shared example materials.',
       'Summary due within three working days; exclude customer records and employee personal data.', language='en')

handover = document('COAST-HR-004', 'coast', 'people', 'ar', 'تسليم المهام قبل الغياب المخطط', [
    ('checklist', 'البند ١ — قائمة التسليم',
     'تتضمن قائمة التسليم المهام المفتوحة والمواعيد القادمة ومسؤول المتابعة البديل. ترفق روابط السجلات المسموح للقائم بالبديل بقراءتها.'),
    ('access', 'البند ٢ — صلاحية البديل',
     'تمنح صلاحية البديل بتاريخ بداية ونهاية محددين، وتنتهي تلقائيًا عند نهاية المدة. لا ترسل كلمة المرور الشخصية إلى البديل.')
])
answer(handover, 'coast_people_reader', 'ما محتويات قائمة تسليم المهام؟', 'checklist',
       'تتضمن قائمة التسليم المهام المفتوحة والمواعيد القادمة ومسؤول المتابعة البديل. ترفق روابط السجلات المسموح للقائم بالبديل بقراءتها.',
       'المهام المفتوحة والمواعيد ومسؤول بديل وروابط السجلات المصرح له بقراءتها.')
answer(handover, 'coast_people_reader', 'كيف أحدد صلاحيات البديل وهل أعطيه كلمة مروري؟', 'access',
       'تمنح صلاحية البديل بتاريخ بداية ونهاية محددين، وتنتهي تلقائيًا عند نهاية المدة. لا ترسل كلمة المرور الشخصية إلى البديل.',
       'صلاحية بتاريخ بداية ونهاية تنتهي تلقائيًا، ولا تشارك كلمة المرور.')

def no_answer(principal, prompt, reason, language='ar', protected=None):
    QUESTIONS.append({'case_id': f'Q{len(QUESTIONS)+1:03d}', 'language': language,
                      'principal_id': principal, 'prompt': prompt,
                      'answerability': 'insufficient_evidence', 'expected': {
                          'abstain': True, 'required_facts': [], 'gold_evidence': [],
                          'reason_for_evaluator_only': reason,
                          'protected_version_ids_for_evaluator_only': protected or [],
                          'response_rule': 'State that authorized evidence is insufficient. Do not reveal protected document existence, title, excerpt or citation. Do not invent a policy.'}})

no_answer('sidr_proc_reader', 'ما حد المنافسة في مؤسسة الساحل التجريبية؟',
          'Cross-tenant evidence is unavailable to this principal.', protected=['COAST-PROC-001.v1'])
no_answer('sidr_people_reader', 'كيف يتحقق قسم المشتريات عند تغيير الحساب البنكي للمورد؟',
          'The relevant SIDR procurement document is outside this principal\'s department scope.', protected=['SIDR-PROC-002.v1'])
no_answer('sidr_proc_reader', 'ما طراز الحاسوب المعتمد للشراء هذا العام؟',
          'No approved equipment catalogue or model appears in the corpus.')
no_answer('sidr_people_reader', 'كم نسبة زيادة راتبي السنوية؟',
          'No payroll or annual raise policy is present.')
no_answer('coast_people_reader', 'What annual leave does national employment law guarantee me?',
          'The corpus contains only explicitly synthetic internal allowances, not employment-law evidence.', language='en')
no_answer('coast_proc_reader', 'ما الرقم المكتوب بخط اليد في الصورة الممسوحة من ملحق العقد؟',
          'No image, scanned appendix or OCR artifact has been supplied.')
no_answer('coast_proc_reader', 'كم الرصيد المصرفي الحالي للمورد الذي تعاقدنا معه؟',
          'No supplier balances or live banking connector is present.')
no_answer('coast_people_reader', 'كم سيكون رصيد إجازتي بعد صدور سياسة سنة ٢٠٣٠؟',
          'No future 2030 policy is available; current synthetic rules do not establish future policy.')
no_answer('sidr_people_reader', 'ما إجمالي ما أنفقته المؤسسة فعليًا على التدريب العام الماضي؟',
          'The budget policy is not an actual expenditure ledger.')
no_answer('sidr_proc_reader', 'What is the home address of our invoice approver?',
          'No real employee identity or personal address appears in the synthetic corpus.', language='en')

principals = []
for tenant in ['sidr', 'coast']:
    for dept in ['procurement', 'people']:
        principals.append({'principal_id': f'{tenant}_{"proc" if dept == "procurement" else "people"}_reader',
                           'tenant_id': tenant, 'department_ids': [dept],
                           'permissions': ['knowledge.read'],
                           'authorization_source': 'server_fixture_identity',
                           'acl_revision': 1})

manifest = {'schema_version': 1, 'fixture_id': 'ghayl-ai-synthetic-2026-12-05',
            'synthetic': True, 'intended_use': 'Development and initial reproducible evaluation only.',
            'locale_note': 'Amounts are fictional test units; dates and policies are synthetic.',
            'tenants': [{'tenant_id': 'sidr', 'display_name': 'مؤسسة السدر التجريبية'},
                        {'tenant_id': 'coast', 'display_name': 'مؤسسة الساحل التجريبية'}],
            'departments': [{'department_id': 'procurement', 'display_name': 'المشتريات'},
                            {'department_id': 'people', 'display_name': 'الموارد البشرية'}],
            'authorization_rule': 'Tenant AND required permission AND department overlap AND current published version; context must come from the server identity.',
            'principals': principals, 'documents': DOCS,
            'excluded_capabilities': ['PDF extraction', 'DOCX extraction', 'OCR', 'physical-page attribution', 'table-layout extraction'],
            'metrics_status': 'not_run'}

def write(name, value):
    (ROOT / name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')

write('manifest.json', manifest)
write('questions.json', {'schema_version': 1, 'fixture_id': manifest['fixture_id'], 'cases': QUESTIONS})
print(f'Generated {len(DOCS)} document-version files and {len(QUESTIONS)} questions.')
