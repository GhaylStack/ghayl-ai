#!/usr/bin/env python3
"""Ghayl AI local guide. The actual application is launched by scripts/run-native.py."""
import argparse
import getpass
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import warnings
import webbrowser

ROOT = Path(__file__).resolve().parent
NATIVE = ROOT / "scripts/run-native.py"
DB = "DatabaseOptions__ConnectionString"
GUIDE = "https://ghaylstack.github.io/ghayl-ai/{}/demo/"

HELP = {
    "en": """Ghayl AI  |  Python 3.11+

  python g.py demo --lang en       Open four sample questions in your browser
  python g.py doctor --lang en     Check local setup without starting services
  python g.py run --lang en        Start the prepared local app
  python g.py run --build --lang en    Restore dependencies and build before starting

Arabic is the default. Add --no-open to demo to print the link only.
For doctor and run, add --llama-server PATH if llama-server is outside PATH.
See docs/CLI.md for setup. Use python scripts/run-native.py --help for all native options.
""",
    "ar": """غيل للذكاء الاصطناعي  |  Python 3.11+

  python g.py demo        جرّب أربعة أسئلة في المتصفح
  python g.py doctor      افحص التجهيز دون تشغيل الخدمات
  python g.py run         شغّل التطبيق المجهّز محليًا
  python g.py run --build    ثبّت التبعيات وابنِ التطبيق ثم شغّله

استخدم --lang en للإنجليزية. أضف --no-open إلى demo لعرض الرابط فقط.
للفحص والتشغيل أضف --llama-server PATH إذا لم يكن الخادم في مسار البحث.
للتجهيز راجع docs/CLI.md. لخيارات المشغّل الكاملة نفّذ python scripts/run-native.py --help.
""",
}


class Parser(argparse.ArgumentParser):
    def error(self, message):
        # Unknown arguments may contain pasted credentials.
        raise ValueError("usage")


def parse(argv):
    parser = Parser(add_help=False, allow_abbrev=False)
    parser.add_argument("command", nargs="?", choices=("demo", "doctor", "run"))
    parser.add_argument("--lang", choices=HELP, default="ar")
    parser.add_argument("-h", "--help", action="store_true")
    parser.add_argument("--no-open", action="store_true")
    parser.add_argument("--build", action="store_true")
    args, native = parser.parse_known_args(argv)
    if args.help or not argv:
        return args, native
    if (not args.command or (args.command == "demo" and native)
            or (args.no_open and args.command != "demo")
            or (args.build and (args.command != "run" or "--no-build" in native))):
        raise ValueError("usage")
    return args, native


def options(native):
    # Inspect only the flags required for the checklist. Preserve the actual
    # arguments so the native launcher remains responsible for validation.
    parser = Parser(add_help=False, allow_abbrev=False)
    parser.add_argument("--llama-server")
    parser.add_argument("--model", type=Path, default=ROOT / ".data/models/ghayl.gguf")
    parser.add_argument("--embedding-model", type=Path, default=ROOT / ".data/models/embedding.gguf")
    parser.add_argument("--retrieval-mode")
    parser.add_argument("--check-backup")
    parser.add_argument("--check", action="store_true")
    return parser.parse_known_args(native)[0]


def local_setup(opts, say):
    problems = []
    if not NATIVE.is_file():
        problems.append(say("Use the full source checkout with scripts/run-native.py.",
                            "استخدم نسخة الكود الكاملة التي تحتوي على scripts/run-native.py."))
    if not shutil.which("dotnet"):
        problems.append(say("Install .NET SDK 11.0.101.", "ثبّت حزمة تطوير ‎.NET SDK 11.0.101."))
    if not shutil.which("node") or not shutil.which("npm"):
        problems.append(say("Install Node.js 24 with npm.", "ثبّت Node.js 24 مع npm."))
    if not opts.llama_server:
        problems.append(say("Supply --llama-server PATH or add llama-server to PATH.",
                            "حدّد مسار الخادم بعد --llama-server أو أضفه إلى PATH."))
    if not (ROOT / "deploy/local/.env").is_file() or not opts.model.is_file() or (
            opts.retrieval_mode != "lexical" and not opts.embedding_model.is_file()):
        problems.append(say("Check the local configuration and models. To prepare the default models (~3.38 GB), run",
                            "راجع الإعدادات والنماذج المحلية. لتجهيز النماذج الافتراضية (نحو 3.38 غيغابايت) نفّذ")
                        + " python scripts/prepare-local.py --skip-media")
    return problems


def built():
    return (ROOT / "clients/dashboard/node_modules/vite/bin/vite.js").is_file() and all(
        (ROOT / f"src/Host/{name}/bin/Debug/net11.0/{name}.dll").is_file()
        for name in ("GhaylAI.Api", "GhaylAI.DbMigrator"))


def diagnosis(output, say):
    # Return fixed messages only. Even a failed version probe can include paths or credentials.
    output = output.rsplit(b": error: ", 1)[-1]
    port = re.search(rb"Loopback port (5080|5174|8099|8100) unavailable", output)
    if port:
        return say("Free local port ", "حرّر المنفذ المحلي ") + port[1].decode()
    for marker, en, ar in (
        (b"pg_restore", "Check pg_restore and the backup file.", "راجع أداة pg_restore وملف النسخة الاحتياطية."),
        (b"archive file", "Pass the archive path to --check-backup.", "حدّد ملف النسخة بعد --check-backup."),
        (b"reasoning-budget", "Choose a reasoning budget from 0 to 512.", "اختر قيمة --reasoning-budget بين 0 و512."),
        (b"local configuration", "Check required keys in deploy/local/.env.", "راجع القيم المطلوبة في deploy/local/.env."),
        (b"GGUF", "Verify the GGUF model files.", "تحقّق من سلامة ملفات النماذج GGUF."),
        (b"llama-server", "Verify the llama-server path and permissions.", "تحقّق من مسار llama-server وصلاحية تشغيله."),
        (b".NET SDK", "Check .NET SDK 11 and global.json.", "تحقّق من ‎.NET SDK 11 وملف global.json."),
        (b"Node", "Check Node.js 24 and npm.", "تحقّق من Node.js 24 وnpm."),
        (b"npm", "Check npm on PATH.", "تحقّق من وجود npm في PATH."),
        (b"without --no-build", "First run needs python g.py run --build.", "للتشغيل الأول نفّذ python g.py run --build."),
    ):
        if marker in output:
            return say(en, ar)
    return say("Check the native options with python scripts/run-native.py --help.",
               "راجع خيارات التشغيل عبر python scripts/run-native.py --help.")


def serve(command, env, say):
    print(say("Starting local services. Keep this terminal open. Ctrl+C stops them.",
              "يبدأ تشغيل الخدمات المحلية. اترك الطرفية مفتوحة واضغط Ctrl+C للإيقاف."), flush=True)
    if "--no-build" not in command:
        print(say("Restoring packages and building the app. The first build can take several minutes.",
                  "يجري تجهيز الحزم وبناء التطبيق. قد يستغرق البناء الأول عدة دقائق."), flush=True)
    # Forward no raw build, migrator or child output. The launcher owns service cleanup.
    with subprocess.Popen(command, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT) as process:
        for line in process.stdout:
            if b"[migrator] finished successfully" in line:
                print(say("Database ready. Loading local models and starting the dashboard.",
                          "قاعدة البيانات جاهزة. يجري تحميل النماذج المحلية وتشغيل لوحة التحكم."), flush=True)
            if line.startswith(b"Ghayl AI: http://localhost:5174"):
                print(say("Open", "افتح"), "http://localhost:5174", flush=True)
                account = "acme / admin@acme.com" if "--seed-demo" in command else "root / admin@root.com"
                print(say("Initial sign-in", "الدخول الأول"), account,
                      say("· DEMO_PASSWORD in deploy/local/.env", "· DEMO_PASSWORD في deploy/local/.env"), flush=True)
        status = process.wait()
    if status:
        print(say("Startup failed. Check PostgreSQL access, build dependencies and local .data/logs.",
                  "تعذّر التشغيل. راجع الاتصال بقاعدة PostgreSQL والتبعيات وسجلات .data/logs المحلية."), file=sys.stderr)
    return status


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    try:
        args, native = parse(argv)
        if args.help or not argv:
            print(HELP[args.lang])
            return 0
        opts = options(native)
    except ValueError:
        print("Check the command / راجع الأمر  python g.py --help", file=sys.stderr)
        return 2

    def say(en, ar):
        return ar if args.lang == "ar" else en

    if args.command == "demo":
        url = GUIDE.format(args.lang)
        print(say("Online simulation with sample data. Open", "محاكاة عبر الإنترنت ببيانات تجريبية. افتح"), url, flush=True)
        if not args.no_open:
            try:
                webbrowser.open_new_tab(url)
            except (OSError, webbrowser.Error):
                pass  # The printed URL remains usable without a desktop browser.
        return 0

    if sys.platform != "linux" or platform.machine().lower() not in {"x86_64", "amd64"}:
        print(say("The documented full installation targets Linux x86-64.",
                  "تستهدف تعليمات التثبيت الكامل Linux x86-64."))
    if not opts.llama_server:
        opts.llama_server = shutil.which("llama-server")
        if opts.llama_server:
            native.extend(["--llama-server", opts.llama_server])
    check_only = args.command == "doctor" or opts.check or opts.check_backup is not None
    problems = local_setup(opts, say)
    if ((not check_only and not args.build) or "--no-build" in native) and not built():
        problems.append(say("Prepare the application with python g.py run --build (may download dependencies).",
                            "جهّز التطبيق عبر python g.py run --build وقد ينزّل ذلك التبعيات."))
    env = os.environ.copy()
    if not os.environ.get(DB, "").strip():
        if os.name == "nt":
            env.pop(DB.upper(), None)
        if not problems and not check_only and sys.stdin.isatty():
            with warnings.catch_warnings():
                warnings.simplefilter("error", getpass.GetPassWarning)
                env[DB] = getpass.getpass(say("Local PostgreSQL connection string (hidden): ",
                                              "سلسلة اتصال PostgreSQL المحلية (مخفية): "))
        if not env.get(DB, "").strip():
            problems.append(say("Set DatabaseOptions__ConnectionString privately for your local test database.",
                                "اضبط DatabaseOptions__ConnectionString بشكل خاص لقاعدة التجربة المحلية."))
    if problems:
        for message in problems:
            print("- " + message, file=sys.stderr)
        print("docs/CLI.md", file=sys.stderr)
        return 2

    command = [sys.executable, str(NATIVE), *native]
    if not check_only and not args.build and "--no-build" not in command:
        command.append("--no-build")
    check = subprocess.run([*command, "--check"], env=env, stdin=subprocess.DEVNULL,
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=110)
    if check.returncode:
        print(diagnosis(check.stdout, say), file=sys.stderr)
        return check.returncode
    print(say("Local checks passed. Database access and model answers still need live testing.",
              "نجح الفحص المحلي. يبقى اختبار اتصال قاعدة البيانات وإجابات النموذج فعليًا."), flush=True)
    if check_only:
        if opts.check_backup:
            print(say("Archive catalog readable. Test a restore separately.", "فهرس الأرشيف مقروء. اختبر الاستعادة بشكل منفصل."))
        if not built():
            print(say("First launch", "للتشغيل الأول"), "python g.py run --build")
        return 0
    return serve(command, env, say)


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        if not stream.isatty():
            stream.reconfigure(encoding="utf-8")
    try:
        if sys.version_info < (3, 11):
            sys.exit("Python 3.11+ required / يلزم Python 3.11 أو أحدث")
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit(130)
    except (OSError, EOFError, getpass.GetPassWarning, subprocess.SubprocessError):
        sys.exit("Check the terminal and setup / راجع الطرفية والتجهيز  docs/CLI.md")
