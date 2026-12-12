#!/usr/bin/env python3
"""Opt-in local HTTP acceptance using a pinned English audio fixture; no paid services."""
from __future__ import annotations

import argparse
from datetime import datetime, timezone
import hashlib
import ipaddress
import json
import os
from pathlib import Path
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

FIXTURE_SHA256 = "59dfb9a4acb36fe2a2affc14bacbee2920ff435cb13cc314a08c13f66ba7860e"


class RejectRedirects(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, response, code, message, headers, new_url):
        return None


class Client:
    def __init__(self, base: str, token: str, tenant: str):
        url = urllib.parse.urlparse(base)
        host = url.hostname or ""
        try:
            local = ipaddress.ip_address(host).is_loopback
        except ValueError:
            local = host == "localhost"
        if url.scheme not in ("http", "https") or not local or url.username or url.password or url.query or url.fragment:
            raise ValueError("Use a loopback HTTP(S) base URL without credentials, query or fragment")
        self.base = base.rstrip("/")
        self.headers = {"Authorization": "Bearer " + token, "tenant": tenant, "Accept": "application/json", "X-Ghayl-App": "admin"}
        self.opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), RejectRedirects())

    def request(self, method: str, path: str, body=None, content_type="application/json", timeout=60):
        data = json.dumps(body).encode() if isinstance(body, dict) else body
        request = urllib.request.Request(self.base + "/api/v1/knowledge" + path, data=data, method=method,
                                         headers=self.headers | {"Content-Type": content_type})
        with self.opener.open(request, timeout=timeout) as response:
            raw = response.read(8 * 1024 * 1024 + 1)
        if len(raw) > 8 * 1024 * 1024:
            raise ValueError("Response exceeded the acceptance bound")
        return json.loads(raw) if raw else None


def multipart(audio: bytes, language="en"):
    boundary = "ghayl-meeting-" + uuid.uuid4().hex
    chunks = [f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="jfk.wav"\r\nContent-Type: audio/wav\r\n\r\n'.encode(), audio, b"\r\n"]
    for name, value in [("title", "Synthetic runtime audio fixture"), ("language", language)]:
        chunks.append(f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode())
    chunks.append(f"--{boundary}--\r\n".encode())
    return b"".join(chunks), "multipart/form-data; boundary=" + boundary


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base-url", default="http://127.0.0.1:5080")
    parser.add_argument("--fixture", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=Path("validation/meeting-api-acceptance.json"))
    parser.add_argument("--exercise-assistant", action="store_true", help="Also call the real local model for answer/summarize/extract; factual correctness remains separate")
    args = parser.parse_args()
    if os.environ.get("GHAYL_AI_TEST_ALLOW_MUTATIONS") != "1":
        raise SystemExit("Set GHAYL_AI_TEST_ALLOW_MUTATIONS=1 for a disposable local test database")
    token = os.environ.get("GHAYL_MEETING_TEST_TOKEN", "")
    tenant = os.environ.get("GHAYL_MEETING_TEST_TENANT", "")
    if not token or not tenant:
        raise SystemExit("Provide the local test token and tenant in GHAYL_MEETING_TEST_TOKEN and GHAYL_MEETING_TEST_TENANT")
    if args.fixture.stat().st_size != 352078:
        raise SystemExit("Only the pinned public English fixture is accepted by this test")
    fixture = args.fixture.read_bytes()
    if hashlib.sha256(fixture).hexdigest() != FIXTURE_SHA256:
        raise SystemExit("The English fixture failed its pinned SHA-256 check")
    client = Client(args.base_url, token, tenant)
    report = {"started_at_utc": datetime.now(timezone.utc).isoformat(), "status": "RUNNING", "fixture_sha256": FIXTURE_SHA256,
              "checks": [], "factual_accuracy": "NOT_ASSESSED", "arabic_transcription_accuracy": "NOT_ASSESSED",
              "assistant_tasks": "REQUESTED" if args.exercise_assistant else "NOT_RUN", "cleanup_errors": [],
              "assistant_task_responses": [],
              "scope": "Real local HTTP transcription, storage and lexical retrieval of one pinned 11-second English fixture; not a meeting-quality benchmark."}
    collection = None
    try:
        status = client.request("GET", "/meetings/status")
        assert status["available"] and status["enabled"], "tools_unavailable"
        report["checks"].append("configured_tools_available")
        collection = client.request("POST", "/collections", {"name": "Meeting runtime " + uuid.uuid4().hex[:8], "visibility": "private"})["id"]
        uuid.UUID(collection)
        for audio, language, check in [(b"invalid wave", "en", "malformed_audio_rejected"), (fixture, "de", "unsupported_language_rejected")]:
            data, content = multipart(audio, language)
            try:
                client.request("POST", f"/collections/{collection}/meetings/transcribe", data, content, 60)
            except urllib.error.HTTPError as error:
                assert error.code == 400, check
                report["checks"].append(check)
            else:
                raise AssertionError(check)
        data, content = multipart(fixture)
        started = time.monotonic()
        response = client.request("POST", f"/collections/{collection}/meetings/transcribe", data, content,
                                  min(status.get("processingTimeoutSeconds", 720) + 30, 930))
        report["transcription_seconds"] = round(time.monotonic() - started, 3)
        assert response["language"] == "en" and 10 <= response["durationSeconds"] <= 12, "language_and_duration"
        segments = response["segments"]
        assert segments and len(segments) <= 6000, "bounded_segments"
        assert all(0 <= s["startSeconds"] <= s["endSeconds"] <= response["durationSeconds"] for s in segments), "timestamps_in_recording"
        text = " ".join(s["text"] for s in segments)
        assert "country" in text.lower(), "fixture_word_observed"
        report.update({"segment_count": len(segments), "duration_seconds": response["durationSeconds"],
                       "transcript_sha256": hashlib.sha256(text.encode()).hexdigest(), "model": response["model"]})
        report["checks"].extend(["real_transcript_returned", "timestamps_in_recording", "fixture_word_observed"])
        document = response["document"]
        assert document["collectionId"] == collection and document["fileName"] == "meeting-transcript.md", "knowledge_document"
        source = client.request("GET", f'/documents/{document["id"]}?version={document["version"]}')
        assert any("country" in s["text"].lower() for s in source["sections"]), "fresh_source_read"
        evidence = client.request("POST", "/search", {"query": "country", "collectionId": collection, "mode": "lexical"})
        assert any(c["documentId"] == document["id"] and c["documentVersion"] == document["version"] for c in evidence), "current_source_retrieved"
        report["checks"].extend(["knowledge_document_stored", "fresh_authorized_source_read", "current_source_lexical_retrieval"])
        if args.exercise_assistant:
            for task, question in [("answer", "What does the speaker ask people to do for their country?"),
                                   ("summarize", "Summarize the speech excerpt."), ("extract", "Extract the action requested from listeners.")]:
                task_record = {"task": task, "question": question, "api_response": None}
                report["assistant_task_responses"].append(task_record)
                answer = client.request("POST", "/ask", {"question": question, "task": task, "collectionId": collection,
                                        "documentId": document["id"] if task != "answer" else None,
                                        "language": "en", "retrievalMode": "lexical"}, timeout=180)
                if isinstance(answer, dict):
                    # Preserve final API content before assertions, including refusals.
                    # Allowlist DTO fields; omit transport/session/provider internals.
                    task_record["api_response"] = {
                        field: answer[field]
                        for field in ("answer", "refused", "reason", "citations", "model", "retrievalMode")
                        if field in answer
                    }
                assert not answer["refused"] and answer["citations"], task + "_supported_response"
                assert all(c["documentId"] == document["id"] and c["documentVersion"] == document["version"] for c in answer["citations"]), task + "_current_source"
                report["checks"].append(task + "_returned_current_source_citations")
            report["assistant_tasks"] = "THREE_API_RESPONSES_CHECKED_NOT_FACTUALLY_GRADED"
        report["status"] = "PASS_AUTOMATED_SCOPE_ONLY"
    except (AssertionError, ValueError, KeyError, TypeError, IndexError, OSError) as error:
        report["status"] = "FAIL"
        report["error_type"] = type(error).__name__
        if isinstance(error, urllib.error.HTTPError): report["error_http_status"] = error.code
        elif isinstance(error, AssertionError): report["failed_check"] = str(error)
    finally:
        if collection:
            try:
                client.request("DELETE", "/collections/" + collection)
                report["checks"].append("temporary_collection_deleted")
            except (OSError, ValueError) as error:
                report["cleanup_errors"].append(type(error).__name__)
                report["status"] = "FAIL"
        report["finished_at_utc"] = datetime.now(timezone.utc).isoformat()
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n")
    print(json.dumps({"status": report["status"], "checks": len(report["checks"]), "cleanup_errors": len(report["cleanup_errors"])}))
    return 0 if report["status"] == "PASS_AUTOMATED_SCOPE_ONLY" else 1


if __name__ == "__main__":
    raise SystemExit(main())
