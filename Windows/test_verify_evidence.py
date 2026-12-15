import hashlib
import json
from pathlib import Path
import tempfile
import unittest

from verify_evidence import check


class VerificationEvidenceTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.data = {
            "case": "McpProject", "verifiedAtUtc": "2026-12-10T12:00:00Z",
            "report": "mcp-project-results.txt", "summary": "PASS: example",
        }
        for name, field, payload in [
            ("DogSC.Windows.exe", "appSha256", b"build A"),
            ("DogSC.Mcp.exe", "mcpSha256", b"cli A"),
            (self.data["report"], "reportSha256", b"\xef\xbb\xbfPASS: example\r\n"),
        ]:
            (self.root / name).write_bytes(payload)
            self.data[field] = hashlib.sha256(payload).hexdigest().upper()
        self.save()

    def save(self, rows=None):
        (self.root / "verification-manifest.json").write_text(
            json.dumps({"schemaVersion": 1, "checks": [self.data] if rows is None else rows}),
            encoding="utf-8-sig",
        )

    def test_matching_report(self):
        self.assertEqual(check(self.root, "McpProject"), self.data)

    def test_unrecorded_case(self):
        with self.assertRaisesRegex(ValueError, "no recorded verification"):
            check(self.root, "RecordingCard")

    def test_old_pass_does_not_apply_to_new_binary(self):
        (self.root / "DogSC.Windows.exe").write_bytes(b"build B")
        with self.assertRaisesRegex(ValueError, r"DogSC.Windows.exe: SHA-256"):
            check(self.root, "McpProject")

    def test_changed_mcp(self):
        (self.root / "DogSC.Mcp.exe").write_bytes(b"cli B")
        with self.assertRaisesRegex(ValueError, r"DogSC.Mcp.exe: SHA-256"):
            check(self.root, "McpProject")

    def test_report_replaced_even_with_pass(self):
        (self.root / self.data["report"]).write_bytes(b"PASS: another run")
        with self.assertRaisesRegex(ValueError, r"results.txt: SHA-256"):
            check(self.root, "McpProject")

    def test_matching_hash_is_not_enough_for_fail_report(self):
        payload = b"FAIL: example"
        (self.root / self.data["report"]).write_bytes(payload)
        self.data["reportSha256"] = hashlib.sha256(payload).hexdigest()
        self.data["summary"] = "FAIL: example"
        self.save()
        with self.assertRaisesRegex(ValueError, "PASS summary"):
            check(self.root, "McpProject")

    def test_latest_entry_takes_precedence(self):
        self.save([self.data, dict(self.data, appSha256="0" * 64)])
        with self.assertRaisesRegex(ValueError, "SHA-256 differs"):
            check(self.root, "McpProject")

    def test_optional_mcp(self):
        self.data.pop("mcpSha256")
        (self.root / "DogSC.Mcp.exe").unlink()
        self.save()
        self.assertEqual(check(self.root, "McpProject"), self.data)


if __name__ == "__main__":
    unittest.main()
