from __future__ import annotations

import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from support import write_json, write_text

from common import sha256_file
from state_evidence import (
    BEGIN_MARKER,
    END_MARKER,
    StateEvidenceError,
    extract_block,
    main,
    render_block,
    render_summary,
    replace_block,
    verify_block,
)


class StateEvidenceTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.plan_summary = {
            "change_id": "ARCH-CHG-TEST",
            "latest_run_id": "run-final",
            "latest_attempt_complete": True,
            "steps": {
                "step-1": {"status": "GREEN_OK", "red_verdict": "RED_OK"},
                "step-2": {"status": "INCOMPLETE", "red_verdict": "INCOMPLETE"},
            },
            "progress": {"required": 4, "observed": 3, "passed": 2, "failed": 1, "skipped": 0, "missing": 1},
            "final_verdict": "INCOMPLETE",
        }
        self.final_summary = {
            "change_id": "ARCH-CHG-TEST",
            "final_run_id": "run-final",
            "final_verdict": "FINAL_PASS",
            "progress": {"required": 4, "passed": 4, "unverified": 0, "blocked": 0},
        }

    def tearDown(self) -> None:
        self.temp.cleanup()

    def test_plan_block_contains_steps_and_progress(self) -> None:
        block = render_block(self.plan_summary, "a" * 64, "plan")
        self.assertIn(BEGIN_MARKER, block)
        self.assertIn(END_MARKER, block)
        self.assertIn("- evidence_summary_sha256: %s" % ("a" * 64), block)
        self.assertIn("step-1: green_ok", block)
        self.assertIn("step-2: in_progress", block)
        self.assertIn("- required: 4", block)

    def test_test_cases_block_requires_final_verdict(self) -> None:
        block = render_block(self.final_summary, "b" * 64, "test-cases")
        self.assertIn("- final_verdict: PASS", block)
        with self.assertRaises(StateEvidenceError):
            render_block(self.plan_summary, "b" * 64, "test-cases")

    def test_replace_appends_or_replaces_the_protected_block(self) -> None:
        block = render_block(self.plan_summary, "a" * 64, "plan")
        appended = replace_block("# Plan state\n", block)
        self.assertTrue(appended.startswith("# Plan state"))
        self.assertIn(block.strip(), appended)
        replacement = render_block({**self.plan_summary, "latest_run_id": "run-new"}, "c" * 64, "plan")
        updated = replace_block(appended, replacement)
        self.assertNotIn("run-final", updated)
        self.assertIn("run-new", updated)
        self.assertEqual(updated.count(BEGIN_MARKER), 1)

    def test_malformed_markers_are_rejected(self) -> None:
        with self.assertRaises(StateEvidenceError):
            extract_block("no markers")
        with self.assertRaises(StateEvidenceError):
            replace_block(BEGIN_MARKER + "\n", "block\n")

    def test_render_summary_hashes_the_file(self) -> None:
        path = write_json(self.root / "evidence-summary.json", self.plan_summary)
        rendered = render_summary(path, "plan")
        self.assertEqual(rendered["summary_sha256"], sha256_file(path))
        self.assertIn(rendered["summary_sha256"], rendered["block"])

    def test_verify_block_detects_tampering(self) -> None:
        summary_path = write_json(self.root / "evidence-summary.json", self.final_summary)
        rendered = render_summary(summary_path, "test-cases")
        text = "# state\n\n" + rendered["block"]
        verified = verify_block(text, summary_path, "test-cases")
        self.assertEqual(verified["summary_sha256"], sha256_file(summary_path))
        tampered = text.replace("final_verdict: PASS", "final_verdict: FAIL")
        with self.assertRaises(StateEvidenceError):
            verify_block(tampered, summary_path, "test-cases")

    def test_cli_write_then_verify(self) -> None:
        summary_path = write_json(self.root / "evidence-summary.json", self.final_summary)
        state_path = write_text(self.root / "test-cases.state.md", "# Test cases state\n")
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = main(
                [
                    "--summary",
                    str(summary_path),
                    "--kind",
                    "test-cases",
                    "--state",
                    str(state_path),
                    "--write",
                ]
            )
        self.assertEqual(code, 0)
        self.assertIn("TEST-EVIDENCE", state_path.read_text(encoding="utf-8"))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = main(
                [
                    "--summary",
                    str(summary_path),
                    "--kind",
                    "test-cases",
                    "--state",
                    str(state_path),
                    "--verify",
                ]
            )
        self.assertEqual(code, 0)
        self.assertEqual(json.loads(output.getvalue())["status"], "success")

    def test_cli_verify_fails_on_tampering(self) -> None:
        summary_path = write_json(self.root / "evidence-summary.json", self.final_summary)
        state_path = write_text(self.root / "test-cases.state.md", "# state\n\n" + render_block(self.final_summary, "d" * 64, "test-cases"))
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = main(
                [
                    "--summary",
                    str(summary_path),
                    "--kind",
                    "test-cases",
                    "--state",
                    str(state_path),
                    "--verify",
                ]
            )
        self.assertEqual(code, 2)
        self.assertEqual(json.loads(output.getvalue())["status"], "error")


if __name__ == "__main__":
    unittest.main()
