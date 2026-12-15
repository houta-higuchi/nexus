from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from support import write_text

from adapters import exit_code
from adapters import junit_xml
from adapters import trx


CASES = [
    {"case_id": "TC-1", "selectors": ["sample::test_a"]},
    {"case_id": "TC-2", "selectors": ["sample::test_b"]},
    {"case_id": "TC-3", "selectors": ["test_c"]},
    {"case_id": "TC-4", "selectors": ["sample::param"]},
]


def junit_xml_document(body: str) -> str:
    return '<?xml version="1.0" encoding="UTF-8"?>\n<testsuite tests="5">\n%s\n</testsuite>\n' % body


TRX_NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"

TRX_CASES = [
    {"case_id": "TC-1", "selectors": ["sample::test_a"]},
    {"case_id": "TC-2", "selectors": ["sample::test_b"]},
    {"case_id": "TC-3", "selectors": ["test_c"]},
    {"case_id": "TC-4", "selectors": ["sample::param"]},
]


def trx_document(results: str, definitions: str = "") -> str:
    return (
        '<?xml version="1.0" encoding="utf-8"?>\n'
        '<TestRun xmlns="%s">\n'
        "  <Results>\n%s\n  </Results>\n"
        "  <TestDefinitions>\n%s\n  </TestDefinitions>\n"
        "</TestRun>\n"
    ) % (TRX_NS, results, definitions)


def trx_result(test_id: str, test_name: str, outcome: str, duration: str = "00:00:00", message: str = "") -> str:
    body = ""
    if message:
        body = (
            "<Output><ErrorInfo><Message>%s</Message><StackTrace>stack</StackTrace></ErrorInfo></Output>"
            % message
        )
    return (
        '<UnitTestResult testId="%s" testName="%s" outcome="%s" duration="%s">%s</UnitTestResult>'
        % (test_id, test_name, outcome, duration, body)
    )


def trx_definition(test_id: str, class_name: str, method_name: str) -> str:
    return '<UnitTest id="%s"><TestMethod className="%s" name="%s" /></UnitTest>' % (
        test_id,
        class_name,
        method_name,
    )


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


class TrxAdapterTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)

    def tearDown(self) -> None:
        self.temp.cleanup()

    def parse(self, results: str, definitions: str = "", cases=None, **kwargs):
        path = write_text(self.root / "report.trx", trx_document(results, definitions))
        return trx.parse(path, TRX_CASES if cases is None else cases, **kwargs)

    def test_maps_pass_fail_skip_and_unknown_selectors(self) -> None:
        payload = self.parse(
            "\n".join(
                [
                    trx_result("1", "sample.test_a", "Passed", "00:00:00.0100000"),
                    trx_result("2", "sample.test_b", "Failed", "00:00:00.0200000", "boom"),
                    trx_result("3", "test_c", "NotExecuted"),
                    trx_result("4", "other.test_unknown", "Passed"),
                ]
            ),
            "\n".join(
                [
                    trx_definition("1", "sample", "test_a"),
                    trx_definition("2", "sample", "test_b"),
                    trx_definition("3", "", "test_c"),
                    trx_definition("4", "other", "test_unknown"),
                ]
            ),
        )
        statuses = {item["case_id"]: item["status"] for item in payload["cases"]}
        self.assertEqual(statuses, {"TC-1": "passed", "TC-2": "failed", "TC-3": "skipped"})
        self.assertEqual(payload["cases"][0]["duration_ms"], 10)
        self.assertEqual(payload["cases"][1]["duration_ms"], 20)
        self.assertIsNotNone(payload["cases"][1]["failure_digest"])
        self.assertEqual(len(payload["issues"]), 1)
        self.assertEqual(payload["issues"][0]["kind"], "unknown_selector")
        self.assertEqual(payload["issues"][0]["test_name"], "other.test_unknown")
        self.assertEqual(payload["checks"], [])

    def test_aggregates_parameterized_results_and_parses_duration(self) -> None:
        payload = self.parse(
            "\n".join(
                [
                    trx_result("1", "sample.param(x: 1)", "Failed", "00:00:00.0100000", "first"),
                    trx_result("1", "sample.param(x: 2)", "Passed", "00:00:00.0200000"),
                ]
            ),
            trx_definition("1", "sample", "param"),
        )
        self.assertEqual(len(payload["cases"]), 1)
        result = payload["cases"][0]
        self.assertEqual(result["case_id"], "TC-4")
        self.assertEqual(result["status"], "failed")
        self.assertEqual(result["retries"], 1)
        self.assertEqual(result["duration_ms"], 30)
        self.assertIsNotNone(result["failure_digest"])

    def test_outcome_mapping_is_conservative(self) -> None:
        payload = self.parse(
            "\n".join(
                [
                    trx_result("1", "sample.test_a", "Inconclusive"),
                    trx_result("2", "sample.test_b", "Error", message="err"),
                    trx_result("3", "test_c", "PassedButRunAborted"),
                ]
            ),
            "\n".join(
                [
                    trx_definition("1", "sample", "test_a"),
                    trx_definition("2", "sample", "test_b"),
                    trx_definition("3", "", "test_c"),
                ]
            ),
        )
        statuses = {item["case_id"]: item["status"] for item in payload["cases"]}
        self.assertEqual(statuses, {"TC-1": "skipped", "TC-2": "failed", "TC-3": "failed"})

    def test_required_ids_limit_reported_cases(self) -> None:
        payload = self.parse(
            "\n".join(
                [
                    trx_result("1", "sample.test_a", "Passed"),
                    trx_result("2", "sample.test_b", "Failed", message="boom"),
                ]
            ),
            "\n".join(
                [
                    trx_definition("1", "sample", "test_a"),
                    trx_definition("2", "sample", "test_b"),
                ]
            ),
            required_ids=["TC-1"],
        )
        self.assertEqual([item["case_id"] for item in payload["cases"]], ["TC-1"])
        self.assertEqual(payload["cases"][0]["status"], "passed")
        self.assertEqual(payload["issues"], [])

    def test_required_ids_still_report_unknown_selectors(self) -> None:
        payload = self.parse(
            trx_result("9", "other.test_unknown", "Passed"),
            trx_definition("9", "other", "test_unknown"),
            required_ids=["TC-1"],
        )
        self.assertEqual(payload["cases"], [])
        self.assertEqual(len(payload["issues"]), 1)

    def test_missing_artifact_with_nonzero_exit_synthesizes_failed_required_cases(self) -> None:
        missing = self.root / "missing.trx"
        payload = trx.parse(missing, TRX_CASES, required_ids=["TC-2", "TC-1"], exit_code=1)
        self.assertEqual([item["case_id"] for item in payload["cases"]], ["TC-1", "TC-2"])
        for item in payload["cases"]:
            self.assertEqual(item["status"], "failed")
            self.assertEqual(item["retries"], 0)
            self.assertEqual(item["duration_ms"], 0)
            self.assertEqual(len(item["failure_digest"]), 64)
            self.assertIn("TRX artifact was not produced", item["note"])
        self.assertEqual(payload["checks"], [])
        self.assertEqual(payload["issues"], [])

    def test_missing_artifact_synthesis_includes_unknown_required_ids(self) -> None:
        missing = self.root / "missing.trx"
        payload = trx.parse(missing, TRX_CASES, required_ids=["TC-1", "TC-EXTRA"], exit_code=2)
        self.assertEqual([item["case_id"] for item in payload["cases"]], ["TC-1", "TC-EXTRA"])
        self.assertEqual(payload["cases"][1]["raw_selector"], "TC-EXTRA")
        self.assertEqual(payload["cases"][1]["status"], "failed")

    def test_missing_artifact_without_nonzero_exit_is_adapter_error(self) -> None:
        missing = self.root / "missing.trx"
        with self.assertRaises(trx.AdapterError):
            trx.parse(missing, TRX_CASES, required_ids=["TC-1"], exit_code=0)
        with self.assertRaises(trx.AdapterError):
            trx.parse(missing, TRX_CASES, required_ids=["TC-1"], exit_code=None)
        with self.assertRaises(trx.AdapterError):
            trx.parse(missing, TRX_CASES, exit_code=1)

    def test_invalid_trx_xml_is_adapter_error(self) -> None:
        path = write_text(self.root / "broken.trx", "<TestRun>")
        with self.assertRaises(trx.AdapterError):
            trx.parse(path, TRX_CASES)
        path = write_text(self.root / "not-trx.trx", '<?xml version="1.0"?><testsuite/>')
        with self.assertRaises(trx.AdapterError):
            trx.parse(path, TRX_CASES)

    def test_missing_definitions_fall_back_to_method_name(self) -> None:
        cases = [{"case_id": "TC-1", "selectors": ["test_a"]}]
        payload = self.parse(
            trx_result("1", "sample.test_a(value: 1)", "Passed", "00:00:00.0010000"),
            cases=cases,
        )
        self.assertEqual([(item["case_id"], item["status"]) for item in payload["cases"]], [("TC-1", "passed")])
        self.assertEqual(payload["issues"], [])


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
