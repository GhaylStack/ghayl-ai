# غيل AI من الطرفية

[English](#ghayl-ai-from-the-terminal) · [دليل التثبيت](../START-HERE.md)

**للتجربة دون تثبيت** افتح [الأسئلة الأربعة](https://ghaylstack.github.io/ghayl-ai/ar/demo/) في المتصفح. تستخدم التجربة بيانات افتراضية. لتجربة مستنداتك شغّل التطبيق محليًا.

إذا كانت لديك نسخة المشروع التي تحتوي على `g.py`، افتح الطرفية في مجلدها. استخدم Python 3.11 أو أحدث. استبدل `python` بـ `python3` إذا لزم الأمر. لا تحتاج الأداة نفسها إلى حزم إضافية.

```sh
python g.py --help
python g.py demo
python g.py doctor
```

يفتح `demo` التجربة في المتصفح. لعرض الرابط فقط أضف `--no-open`. يبيّن `doctor` ما ينقص جهازك. لا يتصل بقاعدة البيانات ولا ينزّل نماذج ولا يغيّر البيانات.

## تشغيل التطبيق محليًا

1. اتبع [دليل التجهيز](../START-HERE.md). يستهدف التثبيت الكامل Linux x86-64 مع ‎.NET SDK 11.0.101 وNode.js 24 وnpm وقاعدة PostgreSQL 18.7 مستقلة وخادم `llama-server` متوافق. لا تستخدم قاعدة الإنتاج.
2. نفّذ `python scripts/prepare-local.py --skip-media` لتوليد الإعدادات الخاصة وتنزيل النموذجين الافتراضيين (نحو 3.38 غيغابايت). يتطلب التعرّف الضوئي والتفريغ الصوتي إعدادًا إضافيًا.
3. اضبط `DatabaseOptions__ConnectionString` بالطريقة الخاصة الموضّحة في دليل التجهيز. إذا لم تضبطها يطلبها `run` في الطرفية دون إظهار ما تكتبه. لا تضعها في سطر الأوامر. إذا لم يكن الخادم في `PATH` فأضف `--llama-server "/path/to/llama-server"` إلى أوامر الفحص والتشغيل مع استبدال المسار.

```sh
python g.py doctor
python g.py run --build
```

يستعيد `--build` التبعيات وقد ينزّلها، ثم يبني التطبيق. يطبّق التشغيل ترحيلات قاعدة البيانات ويهيّئ الحساب الأول. عند ظهور الرابط افتح [التطبيق المحلي](http://localhost:5174). أدخل المؤسسة `root` والحساب `admin@root.com` وكلمة المرور الأولية `DEMO_PASSWORD` من `deploy/local/.env`. غيّرها بعد الدخول. للإيقاف اضغط Ctrl+C. للتشغيل التالي استخدم `python g.py run`. بعد تحديث الكود أعد البناء.

تقبل الأداة خيارات المشغّل الأصلي. يعرضها `python scripts/run-native.py --help`. يفحص `--check-backup` فهرس الأرشيف فقط ثم يتوقف. اختبر الاستعادة منفصلة. استخدم `--seed-demo` مع قاعدة مؤقتة فقط.

## Ghayl AI from the terminal

[Try four simulated questions](https://ghaylstack.github.io/ghayl-ai/en/demo/) without installing anything. To use your own documents, run the local app.

Open a terminal in a checkout containing `g.py`. Use Python 3.11+ (`python3` on some systems). The CLI uses only the standard library. Arabic is the default. Place `--lang en` before or after a command.

```sh
python g.py --lang en --help
python g.py demo --lang en
python g.py doctor --lang en
```

Add `--no-open` to print the demo link without opening a browser. The doctor lists missing prerequisites and runs the native local checks. It does not migrate, download models, connect to PostgreSQL or test answers.

1. Follow the [installation guide](../START-HERE.en.md). The documented full setup targets Linux x86-64 with .NET SDK 11.0.101, Node.js 24, npm, a dedicated PostgreSQL 18.7 test database and a compatible `llama-server`. Keep production databases separate.
2. Run `python scripts/prepare-local.py --skip-media` to create the private configuration and download the two default models (~3.38 GB). OCR and transcription require separate setup.
3. Set `DatabaseOptions__ConnectionString` privately as shown in the guide. If unset, `run` can prompt for it with hidden input in an interactive terminal. Never pass credentials as arguments. If the server is outside `PATH`, append `--llama-server "/path/to/llama-server"` with its actual path to doctor and run.

```sh
python g.py doctor --lang en
python g.py run --build --lang en
```

The explicit `--build` option restores dependencies, potentially downloading packages, and builds the app. Launch applies migrations and seeds the first account. When ready, open [localhost:5174](http://localhost:5174). Use tenant `root`, account `admin@root.com` and the initial `DEMO_PASSWORD` from `deploy/local/.env`. Change the password after signing in. Stop with Ctrl+C. Restart unchanged builds with `python g.py run --lang en`. Rebuild after code changes.

Native launcher options are forwarded. See `python scripts/run-native.py --help`. The `--check-backup` option checks the archive catalog and exits. Test a restore separately. Use `--seed-demo` only on a disposable database.
