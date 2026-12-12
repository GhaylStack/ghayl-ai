# استيراد ملف نصي من Google Drive أو Microsoft 365

[English](#import-one-cloud-document) · [التشغيل المحلي](../../START-HERE.md)

تحفظ الأداة نسخة نصية مستقلة في غيل. لن تتزامن التغييرات اللاحقة أو صلاحيات المصدر أو حذفه مع النسخة المحلية. لا تستورد إلا ملفًا تملك حق نسخه. إذا تغيّر التفويض، احذف النسخة المحلية من مكتبة المعرفة عند الحاجة.

1. شغّل خادم غيل من **نسخة الكود هذه** على الجهاز نفسه. لا يدعم أرشيف v1.0.0 الأصلي مسار الاستيراد الجديد. في مكتبة المعرفة أنشئ مجموعة خاصة باسم فريد دون مشاركة مع أي عضو. استخدم حسابًا يملك المجموعة وله صلاحية إدارة المعرفة.
2. احصل من أداة OAuth المعتمدة لدى مؤسستك على **رمز وصول مؤقت** للخدمة المختارة. استخدم صلاحية Google ‏`drive.file` لملف منحته للتطبيق أو صلاحية Microsoft Graph المفوّضة `Files.Read` حيث تكفي. قد تتطلب المكتبة موافقة المسؤول. لا تستخدم كلمة مرور حسابك السحابي أو رمز تحديث أو سر التطبيق.
3. في Google Docs انسخ المعرّف الواقع بين `/document/d/` و`/edit` من رابط المستند. لملف نصي في Drive خذ المعرّف بعد `/file/d/`. في Microsoft اطلب معرّف العنصر `id` ومعرّف مكتبته `parentReference.driveId` من مسؤول الربط. اترك معرّف المكتبة فارغًا عند اختيار ملف من OneDrive الخاص بك.
4. افتح طرفية خاصة في مجلد المشروع، واختر أمرًا واحدًا.

```bash
python3 scripts/import_cloud_text.py google --ar
python3 scripts/import_cloud_text.py microsoft --ar
```

5. أدخل المؤسسة والبريد وكلمة مرور **غيل** واسم المجموعة. أدخل المعرّفات المطلوبة ثم رمز الوصول عند الطلب المخفي. راجع اسم الملف، وأجب بنعم لنسخه. افتح المجموعة وتحقّق من النص. لا ترسل الرموز في المحادثة ولا تضعها في سطر الأوامر.
6. إذا لم تجد المجموعة فتأكّد من أنها خاصة وغير مشتركة وباسم فريد. عند ظهور 409 راجع المشاركة أولًا. عند انقطاع الاتصال تحقّق من المكتبة قبل إعادة المحاولة لأن كل استيراد ينشئ مستندًا جديدًا.

يدعم الاستيراد مستند Google كنص عادي وملفات النص وMarkdown بترميز UTF-8 حتى 1 ميبيبايت و500 ألف وحدة UTF-16 معًا. لا يستورد صورًا أو مرفقات أو ملفات Word. يُضاف إلى العنوان اسم الخدمة وبصمة مختصرة لمعرّف الملف وإصداره. لا تُحفظ الروابط الموقّعة أو رموز الوصول في المستند. تحقّق الاختبار من الخدمة المحلية ببيانات سحابية تجريبية فقط.

## Import one cloud document

[Local setup](../../START-HERE.en.md) · [Background connector simulations](connector-simulation.md)

The terminal tool makes one independent text copy. Import only material you are allowed to retain locally. Source edits, deletions and permission changes do not propagate. Remove the local document when its retention or access authorization ends.

1. Start the API from this checkout at `http://127.0.0.1:5080`. The original v1.0.0 archive lacks the guarded import endpoint. In Knowledge library, create a uniquely named private collection with no shared members. Sign in as its owner with Knowledge management permission.
2. Obtain a short-lived OAuth access token through your organization's approved application. For [Google Drive](https://developers.google.com/workspace/drive/api/guides/api-specific-auth), prefer `drive.file` for a file you authorized for that app. For [Microsoft Graph](https://learn.microsoft.com/en-us/graph/api/driveitem-get-content?view=graph-rest-1.0), use delegated `Files.Read` where sufficient. Ask your administrator about library permissions. Never supply a cloud password, refresh token or application secret.
3. For Google Docs, copy the ID between `/document/d/` and `/edit`. For a Drive file, use the ID following `/file/d/`. For Microsoft, get the Graph item's `id` and `parentReference.driveId` from the approved integration. Leave the drive ID blank for your own OneDrive.
4. Open a private interactive terminal at the repository root and choose one command.

```bash
python3 scripts/import_cloud_text.py google
python3 scripts/import_cloud_text.py microsoft
```

5. Enter your Ghayl tenant, email, **Ghayl** password, collection name and file identifiers. Enter the provider access token only at its hidden prompt. Check the displayed filename and confirm. Open the resulting document in Knowledge library to verify the copy.
6. If the collection cannot be selected, verify its name, ownership and sharing. An HTTP 409 means the collection changed or is shared. Check the library before retrying a network error. Each import creates a separate document.

### Scope and verification

- [Drive v3](https://developers.google.com/workspace/drive/api/guides/manage-downloads) exports Google Docs as plain text or reads a text file. [Graph v1.0](https://learn.microsoft.com/en-us/graph/api/resources/driveitem?view=graph-rest-1.0) reads a regular file from OneDrive or a SharePoint library via its temporary download URL. Supported download hosts are subdomains of `sharepoint.com`, `files.1drv.com` and `onedriveusercontent.com`. Redirects and other hosts are refused.
- File types are `text/plain` and `text/markdown` in UTF-8, with limits of 1 MiB and 500,000 UTF-16 units. Word, images and attachments are excluded. The title includes the provider and a short SHA-256 fingerprint of the source identity and revision. This is a provenance label, not a digital signature.
- The tool contacts the selected provider directly via HTTPS, checks the source revision before and after downloading, and sends only the title and text to the local document endpoint. The API rechecks ownership, revision and sharing in the write transaction. Cloud tokens are held in process memory only. No account is linked to Ghayl.
- Run `python3 -m unittest discover -s validation -p test_cloud_import.py` for offline checks. To include API readback and a stale revision test, use the disposable local setup and opt-in from [the development guide](../../DEVELOPMENT.md#optional-live-arabic-regression), substituting this test command for the Arabic test. Both paths use simulated provider replies. Live cloud authentication and tenant-specific permissions remain unverified.
