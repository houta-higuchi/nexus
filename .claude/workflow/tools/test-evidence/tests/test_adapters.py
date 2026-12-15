from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from support import write_text

from adapters import exit_code
from adapters import junit_xml


CASES = [
    {"case_id": "TC-1", "selectors": ["sample::test_a"]},
    {"case_id": "TC-2", "selectors": ["sample::test_b"]},
    {"case_id": "TC-3", "selectors": ["test_c"]},
    {"case_id": "TC-4", "selectors": ["sample::param"]},
]


def junit_xml_document(body: str) -> str:
    return '<?xml version="1.0" encoding="UTF-8"?>\n<testsuite tests="5">\n%s\n</testsuite>\n' % body


class JUnitAdapterTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)

    def tearDown(self) -> None:
        self.temp.cleanup()

    def parse(self, body: str):
        path = write_text(self.root / "report.xml", junit_xml_document(body))
        return junit_xml.parse(path, CASES)

    def test_maps_pass_fail_skip_and_unknown_selectors(self) -> None:
        payload = self.parse(
            """
            <testcase classname="sample" name="test_a" time="0.01"/>
            <testcase classname="sample" name="test_b" time="0.02"><failure>boom</failure></testcase>
            <testcase name="test_c" time="0.03"><skipped/></testcase>
            <testcase classname="other" name="test_unknown" time="0.04"/>
            """
        )
        statuses = {item["case_id"]: item["status"] for item in payload["cases"]}
        self.assertEqual(statuses, {"TC-1": "passed", "TC-2": "failed", "TC-3": "skipped"})
        self.assertEqual(len(payload["issues"]), 1)
        self.assertEqual(payload["issues"][0]["kind"], "unknown_selector")
        self.assertEqual(payload["checks"], [])

    def test_aggregates_parameterized_cases_and_marks_retries(self) -> None:
        payload = self.parse(
            """
            <testcase classname="sample" name="param" time="0.01"><failure>first</failure></testcase>
            <testcase classname="sample" name="param" time="0.02"/>
            """
        )
        self.assertEqual(len(payload["cases"]), 1)
        result = payload["cases"][0]
        self.assertEqual(result["case_id"], "TC-4")
        self.assertEqual(result["status"], "failed")
        self.assertEqual(result["retries"], 1)
        self.assertEqual(result["duration_ms"], 30)
        self.assertIsNotNone(result["failure_digest"])

    def test_missing_artifact_is_adapter_error(self) -> None:
        with self.assertRaises(junit_xml.AdapterError):
            junit_xml.parse(self.root / "missing.xml", CASES)

    def test_invalid_xml_is_adapter_error(self) -> None:
        path = write_text(self.root / "broken.xml", "<testsuite>")
        with self.assertRaises(junit_xml.AdapterError):
            junit_xml.parse(path, CASES)


class ExitCodeAdapterTests(unittest.TestCase):
    def test_zero_means_passed(self) -> None:
        payload = exit_code.build(0, ["CHK-1"], "typecheck.txt")
        self.assertEqual(payload["cases"], [])
        self.assertEqual(payload["checks"][0]["check_id"], "CHK-1")
        self.assertEqual(payload["checks"][0]["status"], "passed")
        self.assertEqual(payload["checks"][0]["exit_code"], 0)

    def test_nonzero_means_failed(self) -> None:
        payload = exit_code.build(2, ["CHK-1"], "build.txt")
        self.assertEqual(payload["checks"][0]["status"], "failed")
        self.assertEqual(payload["checks"][0]["exit_code"], 2)

    def test_requires_a_check(self) -> None:
        with self.assertRaises(exit_code.AdapterError):
            exit_code.build(0, [], "empty.txt")


if __name__ == "__main__":
    unittest.main()
