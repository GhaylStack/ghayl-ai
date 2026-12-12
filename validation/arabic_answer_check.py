#!/usr/bin/env python3
"""Opt-in Arabic regression for the disposable local launcher. No model output is logged."""
import os
import re
import sys
from urllib.request import ProxyHandler, build_opener
from uuid import uuid4

from knowledge_api_acceptance import ApiError, Client, KNOWLEDGE, RejectRedirects, citation_errors

ORIGIN = "http://127.0.0.1:5080"
QUESTION = "كم سنة تحتفظ مؤسسة التجربة بالسجلات؟"
SEVEN = r"(?<!\d)(?:سبع(?:ة|ا)?|[7٧])"
THREE = r"(?<!\d)(?:ثلاث(?:ة|ا)?|[3٣])"


class CheckFailure(Exception):
    """Fixed diagnostic labels only. Never include data returned by the API."""


def require(condition, label):
    if not condition:
        raise CheckFailure(label)


def grounded(reply, doc, expected, obsolete):
    answer = re.sub(r"[\u064b-\u065f\u0640]", "", reply.get("answer") or "")
    citations = reply.get("citations") or []
    return (reply.get("refused") is False and bool(citations)
            and bool(re.search(expected + r"\s*(?:سنوات|أعوام|سنة)", answer))
            and not re.search(obsolete + r"\s*(?:سنوات|أعوام|سنة)", answer)
            and all(c["documentId"] == doc["id"] and c["documentVersion"] == doc["version"]
                    and re.search(expected, c["quote"]) for c in citations))


def run(client):
    _, collection = client.request("POST", KNOWLEDGE + "/collections", {
        "name": "Arabic QA " + uuid4().hex[:12], "description": "Synthetic data",
        "visibility": "private", "allowedUserIds": [],
    })
    cid = collection["id"]
    path = KNOWLEDGE + "/collections/" + cid
    try:
        previous = None
        for version, duration, expected, obsolete in [(1, "سبع", SEVEN, THREE), (2, "ثلاث", THREE, SEVEN)]:
            body = {"title": "سياسة الاحتفاظ بالسجلات",
                    "text": f"تحتفظ مؤسسة التجربة بالسجلات لمدة {duration} سنوات من تاريخ إغلاق الملف. هذه سياسة تجريبية لا تخص مؤسسة حقيقية."}
            if previous:
                body.update(documentId=previous["id"], expectedVersion=previous["version"])
            _, doc = client.request("POST", path + "/documents/text", body)
            require(doc["version"] == version, "Unexpected version")
            if previous:
                require(doc["id"] == previous["id"], "Replacement created another document")
                client.request("GET", old_source, expected=(404,))
                print("PASS obsolete citation unavailable", flush=True)
            prompt = {"question": QUESTION, "collectionId": cid, "documentId": doc["id"], "language": "ar"}
            _, reply = client.request("POST", KNOWLEDGE + "/ask", prompt)
            require(grounded(reply, doc, expected, obsolete), f"Arabic answer or citation mismatch v{version}")
            require(not citation_errors(client, reply["citations"]), "Citation differs from source")
            print(f"PASS Arabic answer and verified citation v{version}", flush=True)
            old_source = reply["citations"][0]["sourceUrl"]
            previous = doc
        prompt["question"] = "من هو الموظف المخول بالموافقة على إتلاف السجلات؟"
        _, reply = client.request("POST", KNOWLEDGE + "/ask", prompt)
        require(reply.get("refused") is True and not reply.get("citations"), "Unsupported question was not refused")
        print("PASS unsupported question refused", flush=True)
    finally:
        client.request("DELETE", path, expected=(204,))
        print("PASS synthetic collection removed", flush=True)


def main():
    if os.getenv("GHAYL_AI_TEST_ALLOW_MUTATIONS") != "1" or not os.getenv("GHAYL_AI_TEST_ADMIN_PASSWORD"):
        sys.exit("Set the disposable-test opt-in and test admin password first.")
    client = Client(ORIGIN, "root")
    client.opener = build_opener(ProxyHandler({}), RejectRedirects())
    try:
        run(client.login("admin@root.com", os.environ["GHAYL_AI_TEST_ADMIN_PASSWORD"]))
    except ApiError as error:
        sys.exit(f"Local API failed with HTTP {error.status}")
    except CheckFailure as error:
        sys.exit(str(error))
    except (OSError, ValueError, KeyError, TypeError) as error:
        sys.exit(f"Arabic check failed ({type(error).__name__}). Review the last completed step.")


if __name__ == "__main__":
    main()
