from __future__ import annotations

import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path
from typing import Any, Dict, Optional, Tuple

from support import (
    case_result,
    check_result,
    clone,
    make_result,
    prepare_repo,
    reduce_default,
    result_for_phase,
    write_manifest,
    default_manifest,
)

from common import sha256_file
from manifest import canonical_manifest_hash
from reducer import ReducerError, main as reducer_main, reduce_evidence


class ReducerTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.repo = prepare_repo(self.root)
        self.manifest = default_manifest(self.repo)
        write_manifest(self.root, self.manifest)
        self.evidence = self.root / "evidence"
        self.digest = canonical_manifest_hash(self.manifest)

    def tearDown(self) -> None:
        self.temp.cleanup()

    def profile(self, phase: str):
        return next(item for item in self.manifest["run_profiles"] if item["phase"] == phase)

    def test_three_phase_run_reaches_final_pass(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="passed")
        result_for_phase(self.repo, self.evidence, self.manifest, "final", status="passed")
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["final_verdict"], "FINAL_PASS")
        self.assertEqual(summary["final_errors"], [])
        self.assertEqual(summary["steps"]["step-1"]["red_verdict"], "RED_OK")
        self.assertEqual(summary["steps"]["step-1"]["green_verdict"], "GREEN_OK")
        self.assertEqual(summary["steps"]["step-1"]["status"], "GREEN_OK")
        self.assertEqual(summary["progress"], {
            "required": 1,
            "observed": 1,
            "missing": 0,
            "passed": 1,
            "failed": 0,
            "skipped": 0,
            "blocked": 0,
            "unverified": 0,
        })
        self.assertNotIn("generated_at", summary)
        self.assertEqual(len(summary["final_result_sha256"]), 64)
        self.assertEqual(len(summary["profiles"]["step-1-final"]["result_sha256"]), 64)
        second = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary, second)

    def test_red_only_is_incomplete(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "RED_OK")
        self.assertEqual(summary["profiles"]["step-1-green"]["verdict"], "INCOMPLETE")
        self.assertEqual(summary["final_verdict"], "INCOMPLETE")
        self.assertFalse(summary["latest_attempt_complete"])
        self.assertIn("step-1-green", summary["missing_profiles"])
        self.assertEqual(summary["progress"]["failed"], 1)

    def test_red_profile_that_passes_is_invalid(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="passed")
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "RED_INVALID")
        self.assertEqual(summary["steps"]["step-1"]["red_verdict"], "RED_INVALID")

    def test_latest_running_attempt_is_incomplete(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed", run_id="run-old")
        result_for_phase(
            self.repo,
            self.evidence,
            self.manifest,
            "red",
            status="failed",
            run_id="run-new",
            started_at="2026-01-01T00:05:00Z",
        )
        running = self.evidence / "run-running.result.json"
        payload = next(self.evidence.glob("run-new.result.json")).read_text(encoding="utf-8")
        payload = (
            payload.replace("2026-01-01T00:05:00Z", "2026-01-01T00:06:00Z")
            .replace('"run_id": "run-new"', '"run_id": "run-running"')
            .replace('"status": "complete"', '"status": "running"')
        )
        running.write_text(payload, encoding="utf-8")
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["status"], "running")
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "INCOMPLETE")
        self.assertFalse(summary["latest_attempt_complete"])

    def test_green_failure_fails_the_step(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="failed")
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-green"]["verdict"], "FAIL")
        self.assertEqual(summary["steps"]["step-1"]["green_verdict"], "FAIL")
        self.assertEqual(summary["steps"]["step-1"]["status"], "FAIL")

    def test_red_green_fingerprint_mismatch_is_failure(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        fake = {"tests/test_sample.py": "a" * 64}
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="passed")
        result = make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("green"),
            run_id="run-green-mismatch",
            started_at="2026-01-01T00:10:00Z",
            case_results=[case_result("TC-001", "passed")],
            before=fake,
            after=fake,
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["steps"]["step-1"]["status"], "FAIL")
        self.assertTrue(any("fingerprints differ" in item for item in summary["steps"]["step-1"]["errors"][0].values()))

    def test_artifact_hash_mismatch_blocks_the_profile(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed", run_id="run-bad-artifact")
        result = make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("red"),
            run_id="run-bad-artifact-2",
            started_at="2026-01-01T00:11:00Z",
            case_results=[case_result("TC-001", "failed")],
            artifact_hashes_valid=False,
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "BLOCKED")
        self.assertEqual(summary["steps"]["step-1"]["status"], "BLOCKED")
        self.assertEqual(summary["final_verdict"], "BLOCKED")

    def test_test_file_change_is_invalid_red(self) -> None:
        result = make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("red"),
            run_id="run-mutated",
            started_at="2026-01-01T00:00:00Z",
            case_results=[case_result("TC-001", "failed")],
            before={"tests/test_sample.py": "a" * 64},
            after={"tests/test_sample.py": "b" * 64},
            test_files_changed=True,
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "RED_INVALID")

    def test_unknown_profile_result_blocks_final_verdict(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="passed")
        result_for_phase(self.repo, self.evidence, self.manifest, "final", status="passed")
        rogue = self.evidence / "rogue.result.json"
        rogue.write_text(
            '{"profile_id": "rogue", "run_id": "rogue-run", "started_at": "2026-01-01T00:03:00Z", "status": "complete"}',
            encoding="utf-8",
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["unknown_profiles"], ["rogue"])
        self.assertEqual(summary["final_verdict"], "BLOCKED")
        self.assertTrue(any("unknown profile" in item for item in summary["blockers"]))

    def test_duplicate_result_ids_block_profile(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("red"),
            run_id="run-duplicate",
            started_at="2026-01-01T00:12:00Z",
            case_results=[case_result("TC-001", "failed"), case_result("TC-001", "failed")],
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "BLOCKED")

    def test_final_must_be_later_than_green(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="passed")
        result_for_phase(
            self.repo,
            self.evidence,
            self.manifest,
            "final",
            status="passed",
            started_at="2026-01-01T00:00:30Z",
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["final_verdict"], "FAIL")
        self.assertTrue(any("not later" in item for item in summary["final_errors"]))

    def test_final_fingerprint_must_match_green(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="passed")
        fake = {"tests/test_sample.py": "c" * 64}
        make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("final"),
            run_id="run-final-mismatch",
            started_at="2026-01-01T00:20:00Z",
            case_results=[case_result("TC-001", "passed")],
            before=fake,
            after=fake,
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["steps"]["step-1"]["status"], "GREEN_OK")
        self.assertEqual(summary["final_verdict"], "FAIL")
        self.assertTrue(any("fingerprints differ from green" in item for item in summary["final_errors"]))

    def test_approved_hash_mismatch_raises(self) -> None:
        with self.assertRaises(ReducerError):
            reduce_evidence(self.manifest, self.digest, "0" * 64, self.evidence, self.root)

    def run_cli(self, approved: Optional[str] = None) -> Tuple[int, Dict[str, Any]]:
        manifest_path = self.root / "test-manifest.json"
        buffer = io.StringIO()
        with contextlib.redirect_stdout(buffer):
            code = reducer_main(
                [
                    "--manifest",
                    str(manifest_path),
                    "--approved-manifest-sha256",
                    approved if approved is not None else self.digest,
                    "--evidence-dir",
                    str(self.evidence),
                    "--repo-root",
                    str(self.repo["root"]),
                ]
            )
        return code, json.loads(buffer.getvalue())

    def test_cli_reports_summary_path_and_sha256(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, self.manifest, "green", status="passed")
        result_for_phase(self.repo, self.evidence, self.manifest, "final", status="passed")
        code, payload = self.run_cli()
        self.assertEqual(code, 0)
        self.assertEqual(payload["status"], "success")
        self.assertEqual(payload["final_verdict"], "FINAL_PASS")
        summary_path = Path(payload["summary_path"])
        self.assertEqual(summary_path, (self.evidence / "evidence-summary.json").resolve())
        self.assertEqual(payload["summary_sha256"], sha256_file(summary_path))
        on_disk = json.loads(summary_path.read_text(encoding="utf-8"))
        self.assertEqual(on_disk["final_verdict"], "FINAL_PASS")

    def test_cli_rejects_unapproved_manifest_hash(self) -> None:
        code, payload = self.run_cli(approved="0" * 64)
        self.assertEqual(code, 2)
        self.assertEqual(payload["status"], "error")
        self.assertFalse((self.evidence / "evidence-summary.json").exists())

    def test_required_test_file_fingerprint_must_be_present(self) -> None:
        result_for_phase(self.repo, self.evidence, self.manifest, "red", status="failed")
        other = {"other.py": "d" * 64}
        make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("red"),
            run_id="run-no-test-file",
            started_at="2026-01-01T00:13:00Z",
            case_results=[case_result("TC-001", "failed")],
            before=other,
            after=other,
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "BLOCKED")

    def test_case_profile_with_empty_fingerprints_is_blocked(self) -> None:
        make_result(
            self.repo,
            self.evidence,
            self.manifest,
            self.profile("red"),
            run_id="run-empty-fingerprints",
            started_at="2026-01-01T00:00:00Z",
            case_results=[case_result("TC-001", "failed")],
            before={},
            after={},
        )
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "BLOCKED")
        self.assertTrue(any("no test file fingerprints recorded" in item for item in summary["blockers"]))

    def test_checks_only_profile_with_empty_fingerprints_in_mixed_manifest(self) -> None:
        manifest = clone(self.manifest)
        manifest["checks"] = [
            {
                "check_id": "TC-SA-1",
                "kind": "static_analysis",
                "required": True,
                "owner_step": "step-1",
                "covers": ["AC-1"],
                "expected": {"red": "not_applicable", "green": "pass", "final": "pass"},
            }
        ]
        manifest["run_profiles"] = manifest["run_profiles"] + [
            {
                "profile_id": "step-1-sa-%s" % phase,
                "phase": phase,
                "step_id": "step-1",
                "adapter": "exit-code",
                "argv": ["python3", "-c", "import sys; sys.exit(0)"],
                "cwd": ".",
                "required_ids": ["TC-SA-1"],
                "artifact": "sa-%s.txt" % phase,
                "timeout_seconds": 30,
            }
            for phase in ("red", "green", "final")
        ]
        write_manifest(self.root, manifest)
        sa_profiles = {
            item["phase"]: item
            for item in manifest["run_profiles"]
            if item["profile_id"].startswith("step-1-sa-")
        }
        result_for_phase(self.repo, self.evidence, manifest, "red", status="failed")
        result_for_phase(self.repo, self.evidence, manifest, "green", status="passed")
        result_for_phase(self.repo, self.evidence, manifest, "final", status="passed")
        for phase, status, started_at in (
            ("red", "failed", "2026-01-01T00:00:30Z"),
            ("green", "passed", "2026-01-01T00:01:30Z"),
            ("final", "passed", "2026-01-01T00:02:30Z"),
        ):
            make_result(
                self.repo,
                self.evidence,
                manifest,
                sa_profiles[phase],
                run_id="run-sa-%s" % phase,
                started_at=started_at,
                check_results=[check_result("TC-SA-1", status)],
                before={},
                after={},
            )
        summary = reduce_default(manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-sa-red"]["verdict"], "RED_OK")
        self.assertEqual(summary["profiles"]["step-1-sa-green"]["verdict"], "GREEN_OK")
        self.assertEqual(summary["profiles"]["step-1-sa-final"]["verdict"], "PASS")
        self.assertEqual(summary["steps"]["step-1"]["status"], "GREEN_OK")
        self.assertEqual(summary["final_verdict"], "FINAL_PASS")


if __name__ == "__main__":
    unittest.main()
