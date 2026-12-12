#!/usr/bin/env python3
"""Copy one authorized text snapshot from Google Drive or Microsoft Graph into local Ghayl AI."""
import argparse
import getpass
import hashlib
import http.client
import json
from pathlib import Path
import re
import sys
import unicodedata
from urllib.parse import quote, urlsplit
from urllib.request import ProxyHandler, build_opener
from uuid import UUID
import warnings

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from validation.knowledge_api_acceptance import ApiError, Client, KNOWLEDGE, RejectRedirects

GOOGLE = "www.googleapis.com"
GRAPH = "graph.microsoft.com"
GOOGLE_DOC = "application/vnd.google-apps.document"
MAX_BYTES = 1_048_576
TEXT_TYPES = {"text/plain", "text/markdown"}
PROVIDERS = {"google": "Google Drive", "microsoft": "Microsoft Graph"}


class ImportProblem(Exception):
    """Only display fixed messages, never remote response bodies or signed URLs."""


def require(condition, english, arabic):
    if not condition:
        raise ImportProblem(english + " / " + arabic)


def read_remote(host, path, token=None, *, metadata=False):
    # One direct HTTPS GET. No cookies, environment proxies, redirects or automatic retries.
    if token is not None and host not in (GOOGLE, GRAPH):
        raise ImportProblem("Unrecognized API host / خادم غير معتمد")
    headers = {"Authorization": "Bearer " + token} if token else {}
    connection = http.client.HTTPSConnection(host, timeout=20)
    try:
        connection.request("GET", path, headers=headers)
        with connection.getresponse() as response:
            require(response.status == 200, f"Provider HTTP {response.status}. Check access and file ID.",
                    f"رمز الخدمة {response.status}. راجع صلاحية القراءة ومعرّف الملف.")
            content_type = response.headers.get_content_type()
            allowed = {"application/json"} if metadata else TEXT_TYPES | {"application/octet-stream"}
            require(content_type in allowed, "Unexpected response type.", "نوع الاستجابة غير متوقع.")
            limit = 65536 if metadata else MAX_BYTES
            data = response.read(limit + 1)
            require(len(data) <= limit, "Response too large.", "حجم الاستجابة أكبر من الحد.")
            return json.loads(data) if metadata else data
    finally:
        connection.close()


def item_path(provider, file_id, drive_id=""):
    valid = r"[A-Za-z0-9_!\-=]{1,256}"
    require(provider in PROVIDERS and re.fullmatch(valid, file_id), "Use a file ID, not a URL.", "أدخل معرّف الملف دون الرابط.")
    if provider == "google":
        return GOOGLE, "/drive/v3/files/" + quote(file_id)
    require(not drive_id or re.fullmatch(valid, drive_id), "Invalid drive ID.", "معرّف المكتبة غير صالح.")
    root = "/drives/" + quote(drive_id) if drive_id else "/me/drive"
    return GRAPH, "/v1.0" + root + "/items/" + quote(file_id)


def microsoft_download(url):
    # Graph supplies a short-lived signed link. Never forward the OAuth bearer to a CDN.
    parsed = urlsplit(url)
    require(parsed.scheme == "https" and parsed.hostname and parsed.port in (None, 443)
            and parsed.username is None and not parsed.fragment
            and re.fullmatch(r"(?:[a-z0-9-]+\.)+(?:sharepoint\.com|files\.1drv\.com|onedriveusercontent\.com)", parsed.hostname)
            and parsed.path.startswith("/") and not parsed.path.startswith("//"),
            "Unsupported Microsoft download host.", "خادم تنزيل مايكروسوفت غير مدعوم.")
    return parsed.hostname, parsed.path + ("?" + parsed.query if parsed.query else "")


def snapshot(provider, file_id, drive_id, token, confirm):
    host, path = item_path(provider, file_id, drive_id)
    google = host == GOOGLE
    query = "?supportsAllDrives=true&fields=id,name,mimeType,version,trashed,capabilities(canDownload)" if google else ""

    def inspect():
        data = read_remote(host, path + query, token, metadata=True)
        require(data["id"] == file_id, "File identity changed.", "تغيّر معرّف الملف.")
        if google:
            require(data.get("trashed") is False and data["capabilities"].get("canDownload") is True,
                    "File unavailable for download.", "الملف غير متاح للتنزيل.")
            kind, version = data["mimeType"], data["version"]
        else:
            require("file" in data and "deleted" not in data and "remoteItem" not in data,
                    "Select a regular file.", "اختر ملفًا عاديًا.")
            kind, version = data["file"]["mimeType"], data["eTag"]
        require(kind in TEXT_TYPES or (google and kind == GOOGLE_DOC),
                "Choose a Google Doc or UTF-8 text file.", "اختر مستند Google أو ملف نص بترميز UTF-8.")
        require(isinstance(version, str) and version, "Missing source revision.", "إصدار المصدر غير متوفر.")
        return (data["name"], kind, version), data.get("@microsoft.graph.downloadUrl")

    signature, url = inspect()
    name, kind, version = signature
    name = "".join(c for c in name if unicodedata.category(c)[0] != "C").strip()[:80]
    require(name and confirm(name), "Cancelled before download.", "أُلغي الاستيراد قبل التنزيل.")
    if google:
        action = "/export?mimeType=text%2Fplain" if kind == GOOGLE_DOC else "?alt=media&supportsAllDrives=true"
        data = read_remote(host, path + action, token)
    else:
        require(url, "Microsoft download unavailable.", "تعذّر الحصول على رابط التنزيل.")
        data = read_remote(*microsoft_download(url))
    text = data.decode("utf-8-sig")
    require(text.strip() and "\x00" not in text and len(text.encode("utf-16-le")) <= 1_000_000,
            "Expected nonempty text up to 500,000 UTF-16 units.", "النص فارغ أو غير صالح أو يتجاوز الحد المسموح.")
    require(inspect()[0] == signature, "The source changed. Start again.", "تغيّر المصدر. أعد المحاولة.")
    key = hashlib.sha256(f"{host}{path}\n{version}".encode()).hexdigest()[:16]
    return f"{name} [{PROVIDERS[provider]} · {key}]", text


def destination(client, name):
    _, collections = client.request("GET", KNOWLEDGE + "/collections")
    matches = [c for c in collections if c["name"] == name and c.get("canManage") is True
               and c.get("visibility") == "private" and c.get("allowedUserIds") == []]
    require(len(matches) == 1, "Choose a unique private collection you own, with no shared members.",
            "اختر مجموعة خاصة تملكها باسم فريد دون أعضاء آخرين.")
    collection = matches[0]
    return str(UUID(collection["id"])), int(collection["revision"])


def save(client, target, document):
    cid, revision = target
    title, text = document
    # Never retry a POST or fall back to an older server lacking the owner-only check.
    _, saved = client.request("POST", KNOWLEDGE + f"/collections/{cid}/documents/owner-only-text?revision={revision}",
                              {"title": title, "text": text})
    require(saved["collectionId"] == cid and saved["version"] == 1 and saved["chunkCount"] > 0,
            "Check the library before retrying.", "راجع المكتبة قبل إعادة المحاولة.")
    return saved["chunkCount"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("provider", choices=PROVIDERS)
    parser.add_argument("--ar", action="store_true", help="العربية")
    args = parser.parse_args()
    lang = lambda en, ar: ar if args.ar else en
    require(sys.stdin.isatty() and sys.stdout.isatty(), "Use an interactive terminal.", "استخدم طرفية تفاعلية.")
    warnings.simplefilter("error", getpass.GetPassWarning)
    print(lang("One local copy. Changes to cloud permissions will not remove it.",
               "ستُحفظ نسخة محلية مستقلة. تغيير صلاحيات المصدر لن يزيلها."))
    tenant = input(lang("Ghayl tenant: ", "المؤسسة في غيل: ")).strip()
    email = input(lang("Ghayl email: ", "البريد في غيل: ")).strip()
    client = Client("http://127.0.0.1:5080", tenant, timeout=30)
    client.opener = build_opener(ProxyHandler({}), RejectRedirects())
    client.login(email, getpass.getpass(lang("Ghayl password: ", "كلمة مرور غيل: ")))
    target = destination(client, input(lang("Your unshared private collection name: ", "اسم مجموعتك الخاصة غير المشتركة: ")).strip())
    drive_id = ""
    if args.provider == "microsoft":
        drive_id = input(lang("Drive ID (blank for your OneDrive): ", "معرّف المكتبة (اتركه فارغًا لحساب OneDrive): ")).strip()
    file_id = input(lang("File ID: ", "معرّف الملف: ")).strip()
    item_path(args.provider, file_id, drive_id)
    token = getpass.getpass(PROVIDERS[args.provider] + lang(" access token: ", " رمز الوصول المؤقت: ")).strip()
    require(token and token.isascii() and token.isprintable() and not any(c.isspace() for c in token),
            "Invalid token format.", "صيغة الرمز غير صالحة.")

    def confirm(name):
        return input(lang(f"Copy “{name}” into Ghayl? [y/N] ", f"نسخ «{name}» إلى غيل؟ [نعم/لا] ")).strip().lower() in {"y", "yes", "نعم"}

    document = snapshot(args.provider, file_id, drive_id, token, confirm)
    del token
    count = save(client, target, document)
    print(lang(f"Imported one document ({count} chunks). Open Knowledge library.",
               f"تم استيراد مستند واحد في {count} من المقاطع. افتح مكتبة المعرفة."))


if __name__ == "__main__":
    if not sys.stdout.isatty():
        sys.stdout.reconfigure(encoding="utf-8")
    try:
        main()
    except ImportProblem as error:
        sys.exit(str(error))
    except ApiError as error:
        sys.exit(f"Ghayl HTTP {error.status}. Check login, collection and server version. / راجع الدخول والمجموعة وإصدار الخادم.")
    except (KeyboardInterrupt, EOFError, getpass.GetPassWarning):
        sys.exit("Cancelled / أُلغي الاستيراد")
    except (OSError, http.client.HTTPException, TypeError, ValueError, KeyError, AttributeError):
        sys.exit("Request or data error. Check the library before retrying. / تعذّر إتمام الطلب. تحقّق من المكتبة قبل إعادة المحاولة.")
