# محاكاة الموصلات المؤسسية

تقيس هذه المحاكاة قراءة صفحات التغييرات وحماية المستندات بالاعتماد على بيانات اصطناعية. يشغّل الاختبار `ExternalSourceSimulation` بوسيط `IExternalSourceFixtureTransport` محلي. تظل المحاكاة خارج تسجيل خدمات التطبيق، والاتصال بالحسابات الفعلية معطّلًا. يعتمد الوصول في الاختبار على مؤسسة ومورد معتمدين، وعلى قائمة النصوص التي يتيحها رد الخدمة الاصطناعي لكل مستند.

| الموصل | نطاق المحاكاة |
| --- | --- |
| SharePoint | مكتبة محددة، وتحديثات الملفات وحذفها عبر صفحات `driveItem delta` |
| Google Drive | تغييرات ملفات المورد المحدد، وصفحات `changes.list` والحذف أو فقدان الوصول |
| البريد | مجلد بريد واحد في محاكاة Microsoft Graph، وتحديث الرسالة أو خروجها من المجلد |
| ERP | عقد تكامل مستندات للقراءة مع موصل لمصدر افتراضي |

لا تُعتمد الصفحة النهائية إلا بعد التحقق من جميع الصفحات والنطاق. يحجب الاختبار النسخة السابقة عند انتهاء التفويض أو فقدانه أو تعذر التحقق من الخدمة. يبقى آخر مؤشر مزامنة صحيح محفوظًا لاستئناف المحاكاة. يُزال المستند من العرض عند الحذف أو فقدان حق قراءته. لا تنفّذ المحاكاة أي طلبات كتابة لدى مزوّد أو تُرسل بريدًا.

## متطلبات الربط الفعلي

- **SharePoint** يحتاج مستأجر اختبار وموقعًا ومكتبة محددة، ومنح قراءة للموقع المختار، وربط هوية الخدمة ومستخدمي المؤسسة.
- **Google Drive** يحتاج مساحة عمل وملفات أو مجلدات اختبار معتمدة، ونطاق OAuth للقراءة الملائمة، وتحديد كيفية تمثيل الحذف وفقدان التفويض.
- **البريد** يحتاج اختيار المزوّد والبريد أو المجلد المعتمد، وتفويض القراءة، وتحديد أنواع الرسائل والمرفقات والحدود وسياسة الاحتفاظ. تحاكي هذه النسخة Microsoft Graph.
- **ERP** يحتاج اسم النظام وإصداره وواجهة القراءة الموثقة، وطريقة التفويض، ومجالات المستندات ومفاتيحها وإصداراتها، وكيفية ظهور الحذف، وربط الصلاحيات، وبيانات اختبار معتمدة.

تُضبط بيانات الاعتماد خارج المحادثة والمستودع. يحتاج قبول كل خدمة فعلية إلى التحقق من القراءة وعزل المؤسسات وتغيّر الأذونات والحذف وانتهاء التفويض على البيئة المعتمدة.

# Institutional connector simulation

`ExternalSourceSimulation` uses `IExternalSourceFixtureTransport` with synthetic service responses. It checks the approved tenant and resource on each page and publishes only text explicitly available to that fixture. The simulation has no production service registration. Live accounts remain disconnected.

| Adapter | Simulated read scope |
| --- | --- |
| SharePoint | Selected library with Microsoft Graph drive item delta updates and deletes |
| Google Drive | Selected resource with changes, pagination, and deleted or inaccessible files |
| Mail | One mailbox folder with Microsoft Graph message delta updates and removals |
| ERP | Vendor-neutral read contract and a fixture document adapter |

The simulator commits a checkpoint only after all pages validate. A service or authorization failure hides the prior snapshot and retains its last committed checkpoint for retry. A deletion or loss of individual read access removes the item from the visible snapshot.

## Live acceptance inputs

Provide a test tenant and selected library for SharePoint, an approved resource and minimum reading scope for Drive, and a test provider, mailbox and folder for mail. Provide identity and access mappings and agreed deletion semantics for each. For ERP, also provide the vendor and version, published read API and authentication method, document schema and stable identifiers, change tracking or a deletion feed, and an approved synthetic test account and expected records. Configure credentials outside chat and Git.

Vendor protocol references. [Microsoft Graph drive item delta](https://learn.microsoft.com/en-us/graph/api/driveitem-delta?view=graph-rest-1.0). [Google Drive changes](https://developers.google.com/workspace/drive/api/reference/rest/v3/changes/list). [Microsoft Graph message delta](https://learn.microsoft.com/en-us/graph/api/message-delta?view=graph-rest-1.0).
