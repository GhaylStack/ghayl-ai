"""Local-only checks for the live Arabic acceptance criteria."""
import os
import unittest
from unittest.mock import patch

import arabic_answer_check as qa


class ArabicCheckTests(unittest.TestCase):
    def setUp(self):
        self.doc = {"id": "sample", "version": 2}
        self.reply = {"answer": "مدة الاحتفاظ ثلاث سنوات.", "refused": False,
                      "citations": [{"documentId": "sample", "documentVersion": 2,
                                     "quote": "مدة الاحتفاظ ثلاث سنوات."}]}

    def test_arabic_words_and_numerals(self):
        for duration in ("ثلاث", "ثَلَاث", "٣", "3"):
            self.reply["answer"] = duration + " سنوات"
            self.assertTrue(qa.grounded(self.reply, self.doc, qa.THREE, qa.SEVEN))

    def test_wrong_duration_or_conflicting_answer(self):
        for answer in ("ثلاث عشرة سنة", "سبع سنوات", "ثلاث سنوات أو سبع سنوات", "13 سنة"):
            self.reply["answer"] = answer
            self.assertFalse(qa.grounded(self.reply, self.doc, qa.THREE, qa.SEVEN))

    def test_stale_and_unrelated_citations(self):
        for field, value in [("documentVersion", 1), ("documentId", "other"), ("quote", "سبع سنوات")]:
            with patch.dict(self.reply["citations"][0], {field: value}):
                self.assertFalse(qa.grounded(self.reply, self.doc, qa.THREE, qa.SEVEN))

    def test_no_opt_in_no_api_call(self):
        with patch.dict(os.environ, {"GHAYL_AI_TEST_ADMIN_PASSWORD": "synthetic"}, clear=True), \
                patch.object(qa, "Client") as client:
            with self.assertRaises(SystemExit):
                qa.main()
            client.assert_not_called()

    def test_new_answer_uses_current_source_and_refuses_unknowns(self):
        with patch.object(qa, "Client") as client, patch("builtins.print"):
            def version(number, years):
                text = f"مدة الاحتفاظ {years} سنوات."
                doc = {"id": "doc", "version": number}
                citation = {"documentId": "doc", "documentVersion": number, "chunkId": "chunk",
                            "quote": text, "sourceUrl": "/sample?version=" + str(number)}
                return [(200, doc), (200, {"answer": text, "refused": False, "citations": [citation]}),
                        (200, {**doc, "sections": [{"text": text, "chunkId": "chunk"}]})]

            replacement = version(2, "ثلاث")
            client.request.side_effect = [(200, {"id": "example"}), *version(1, "سبع"),
                                          replacement[0], (404, None), *replacement[1:],
                                          (200, {"refused": True, "citations": []}), (204, None)]
            qa.run(client)
            client.request.assert_any_call("GET", "/sample?version=1", expected=(404,))
            client.request.assert_called_with("DELETE", qa.KNOWLEDGE + "/collections/example", expected=(204,))

    def test_cleanup_when_document_creation_fails(self):
        with patch.object(qa, "Client") as client, patch("builtins.print"):
            client.request.side_effect = [(200, {"id": "example"}), RuntimeError(), (204, None)]
            with self.assertRaises(RuntimeError):
                qa.run(client)
            client.request.assert_called_with("DELETE", qa.KNOWLEDGE + "/collections/example", expected=(204,))
