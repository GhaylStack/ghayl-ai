"""Exercise the importer without touching cloud accounts. Optional local test uses a disposable Ghayl database."""
import os
from pathlib import Path
import sys
import unittest
from unittest.mock import MagicMock, patch
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from scripts import import_cloud_text as cloud


GOOGLE = {"id": "selected", "mimeType": cloud.GOOGLE_DOC, "name": "سياسة السجلات", "version": "11",
          "trashed": False, "capabilities": {"canDownload": True}}
GRAPH = {"id": "selected", "file": {"mimeType": "text/plain"}, "name": "Records.txt", "eTag": "demo-tag",
         "@microsoft.graph.downloadUrl": "https://example.sharepoint.com/files/synthetic.txt?sig=synthetic"}
BODY = "تحتفظ مؤسسة التجربة بالسجلات سبع سنوات. Synthetic archive records.".encode()


def sample(provider, data):
    with patch.object(cloud, "read_remote", side_effect=[data, BODY, data]) as reader:
        document = cloud.snapshot(provider, "selected", "library" if provider == "microsoft" else "",
                                  "synthetic", lambda name: True)
    return document, reader


class CloudImportTests(unittest.TestCase):
    def test_drive_export_and_plain_text_operations(self):
        for data, fragment in ((GOOGLE, "/export?mimeType=text%2Fplain"),
                               (dict(GOOGLE, mimeType="text/plain"), "?alt=media")):
            (title, text), reader = sample("google", data)
            self.assertIn("Google Drive", title)
            self.assertEqual(text.encode(), BODY)
            self.assertIn(fragment, reader.call_args_list[1].args[1])
            self.assertTrue(all(call.args[0] == cloud.GOOGLE for call in reader.call_args_list))

    def test_graph_link_does_not_receive_token_or_appear_in_title(self):
        (title, text), reader = sample("microsoft", GRAPH)
        self.assertEqual(reader.call_args_list[1].args, ("example.sharepoint.com", "/files/synthetic.txt?sig=synthetic"))
        self.assertEqual(reader.call_args_list[0].args[1], "/v1.0/drives/library/items/selected")
        self.assertIn("Microsoft Graph", title)
        self.assertNotIn("synthetic", title)
        self.assertEqual(text.encode(), BODY)
        self.assertIn("/me/drive/", cloud.item_path("microsoft", "item")[1])

    def test_invalid_file_type_or_download_denial_stops_before_content(self):
        for data in (dict(GOOGLE, mimeType="application/pdf"), dict(GOOGLE, trashed=True),
                     dict(GOOGLE, capabilities={"canDownload": False}), dict(GOOGLE, id="other")):
            with patch.object(cloud, "read_remote", return_value=data) as reader:
                with self.assertRaises(cloud.ImportProblem):
                    cloud.snapshot("google", "selected", "", "token", lambda _: True)
                self.assertEqual(reader.call_count, 1)

    def test_declining_confirmation_does_not_download(self):
        with patch.object(cloud, "read_remote", return_value=GOOGLE) as reader:
            with self.assertRaises(cloud.ImportProblem):
                cloud.snapshot("google", "selected", "", "token", lambda _: False)
            self.assertEqual(reader.call_count, 1)

    def test_mid_read_changes_and_malformed_text_are_rejected(self):
        for body, metadata in [(BODY, dict(GOOGLE, version="12")), (b"", GOOGLE), (b"a\0b", GOOGLE),
                               (b"\xff", GOOGLE), (b"a" * 500001, GOOGLE)]:
            with patch.object(cloud, "read_remote", side_effect=[GOOGLE, body, metadata]):
                with self.assertRaises((UnicodeDecodeError, cloud.ImportProblem)):
                    cloud.snapshot("google", "selected", "", "token", lambda _: True)

    def test_only_expected_download_hosts_and_item_ids(self):
        for url in ("https://example.invalid/item", "http://a.sharepoint.com/file",
                    "https://x.sharepoint.com:8443/test", "https://a.sharepoint.com.example.invalid/test"):
            with self.assertRaises(cloud.ImportProblem):
                cloud.microsoft_download(url)
        with self.assertRaises(cloud.ImportProblem):
            cloud.item_path("google", "https://example.invalid/")

    def test_no_redirects_or_oversize_reads(self):
        with patch.object(cloud.http.client, "HTTPSConnection") as connection:
            response = connection.return_value.getresponse.return_value.__enter__.return_value
            response.status = 302
            with self.assertRaises(cloud.ImportProblem):
                cloud.read_remote(cloud.GOOGLE, "/demo", "token")
            response.read.assert_not_called()
            response.status = 200
            response.headers.get_content_type.return_value = "text/plain"
            response.read.return_value = b"x" * (cloud.MAX_BYTES + 1)
            with self.assertRaises(cloud.ImportProblem):
                cloud.read_remote(cloud.GOOGLE, "/demo", "token")
            response.read.assert_called_once_with(cloud.MAX_BYTES + 1)

    def test_no_shared_ambiguous_or_read_only_destinations(self):
        client = MagicMock()
        item = {"name": "Inbox", "canManage": True, "visibility": "private", "allowedUserIds": []}
        for items in ([item, item], [dict(item, visibility="tenant")], [dict(item, canManage=False)],
                      [dict(item, allowedUserIds=["member"])]):
            client.request.return_value = (200, items)
            with self.assertRaises(cloud.ImportProblem):
                cloud.destination(client, "Inbox")


@unittest.skipUnless(os.getenv("GHAYL_AI_TEST_ALLOW_MUTATIONS") == "1"
                     and os.getenv("GHAYL_AI_TEST_ADMIN_PASSWORD"), "Needs a disposable local Ghayl API")
class LocalImportTests(unittest.TestCase):
    def test_import_readback_and_stale_revision(self):
        client = cloud.Client("http://127.0.0.1:5080", "root")
        client.opener = cloud.build_opener(cloud.ProxyHandler({}), cloud.RejectRedirects())
        client.login("admin@root.com", os.environ["GHAYL_AI_TEST_ADMIN_PASSWORD"])
        path = cloud.KNOWLEDGE + "/collections"
        name = "Import test " + uuid4().hex
        _, created = client.request("POST", path, {"name": name, "visibility": "private", "allowedUserIds": []})
        collection = path + "/" + created["id"]
        self.addCleanup(client.request, "DELETE", collection, expected=(204,))
        target = cloud.destination(client, name)
        for provider, data in [("google", GOOGLE), ("microsoft", GRAPH)]:
            document, _ = sample(provider, data)
            self.assertGreater(cloud.save(client, target, document), 0)
        _, documents = client.request("GET", collection + "/documents")
        self.assertEqual(len(documents), 2)
        for document in documents:
            _, result = client.request("GET", cloud.KNOWLEDGE + "/documents/" + document["id"])
            self.assertEqual(result["sections"][0]["text"].encode(), BODY)
        client.request("PUT", collection, {"name": name, "visibility": "tenant", "revision": target[1]})
        with self.assertRaises(cloud.ApiError) as failure:
            cloud.save(client, target, ("Blocked copy", "No copy should be stored."))
        self.assertEqual(failure.exception.status, 409)
        self.assertEqual(len(client.request("GET", collection + "/documents")[1]), 2)
