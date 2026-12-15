from __future__ import annotations

import tempfile
import unittest
from pathlib import Path

from support import (
    clone,
    default_case,
    default_manifest,
    prepare_repo,
    reduce_default,
    write_manifest,
)

from common import sha256_file
from manifest import canonical_manifest_hash
from runner import RunnerError, run_profile


class RunnerTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.repo = prepare_repo(self.root)
        self.manifest = default_manifest(self.repo)
        self.path = write_manifest(self.root, self.manifest)
        self.digest = canonical_manifest_hash(self.manifest)
        self.evidence = self.root / "evidence"

    def tearDown(self) -> None:
        self.temp.cleanup()

    def test_red_profile_writes_complete_result_and_artifacts(self) -> None:
        result = run_profile(self.path, self.digest, "step-1-red", self.evidence, self.root)
        self.assertEqual(result["status"], "complete")
        self.assertEqual(result["adapter_status"], "complete")
        self.assertEqual(result["cases"][0]["case_id"], "TC-001")
        self.assertEqual(result["cases"][0]["status"], "failed")
        self.assertFalse(result["timed_out"])
        self.assertEqual(result["test_file_hashes_before"], result["test_file_hashes"])
        self.assertIn("tests/test_sample.py", result["test_file_hashes"])

        paths = {item["path"] for item in result["artifacts"]}
        self.assertIn("red.xml", paths)
        self.assertIn("red.xml.stdout.log", paths)
        self.assertIn("red.xml.stderr.log", paths)
        self.assertFalse(any(path.endswith(".result.json") for path in paths))
        self.assertNotIn(".runner.lock", paths)

        snapshots = list(self.evidence.glob("*.result.json"))
        self.assertEqual(len(snapshots), 1)
        for artifact in result["artifacts"]:
            self.assertTrue((self.evidence / artifact["path"]).is_file())
            self.assertEqual(sha256_file(self.evidence / artifact["path"]), artifact["sha256"])
        self.assertFalse((self.evidence / ".runner.lock").exists())

    def test_red_green_final_produce_final_pass(self) -> None:
        for profile in ("step-1-red", "step-1-green", "step-1-final"):
            run_profile(self.path, self.digest, profile, self.evidence, self.root)
        summary = reduce_default(self.manifest, self.evidence, self.repo)
        self.assertEqual(summary["final_verdict"], "FINAL_PASS")
        self.assertEqual(summary["steps"]["step-1"]["status"], "GREEN_OK")
        self.assertTrue(summary["latest_attempt_complete"])
        self.assertEqual(summary["progress"]["required"], 1)
        self.assertEqual(summary["progress"]["passed"], 1)

    def test_approved_hash_mismatch_is_rejected_before_running(self) -> None:
        with self.assertRaises(RunnerError) as caught:
            run_profile(self.path, "0" * 64, "step-1-red", self.evidence, self.root)
        self.assertIn("approved hash", str(caught.exception))
        self.assertFalse(self.evidence.exists())

    def test_lock_prevents_concurrent_runs(self) -> None:
        self.evidence.mkdir(parents=True)
        lock = self.evidence / ".runner.lock"
        lock.write_text("other", encoding="utf-8")
        with self.assertRaises(RunnerError) as caught:
            run_profile(self.path, self.digest, "step-1-red", self.evidence, self.root)
        self.assertIn("another runner", str(caught.exception))
        self.assertTrue(lock.exists())

    def test_timeout_is_recorded_as_aborted(self) -> None:
        manifest = clone(self.manifest)
        profile = next(item for item in manifest["run_profiles"] if item["profile_id"] == "step-1-red")
        profile["argv"] = ["python3", "-c", "import time; time.sleep(2)"]
        profile["timeout_seconds"] = 1
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        result = run_profile(self.path, digest, "step-1-red", self.evidence, self.root)
        self.assertEqual(result["status"], "aborted")
        self.assertTrue(result["timed_out"])
        self.assertEqual(result["adapter_status"], "error")
        self.assertIn("timed out", result["error"])
        self.assertFalse((self.evidence / ".runner.lock").exists())

    def test_mutated_test_file_is_flagged(self) -> None:
        manifest = clone(self.manifest)
        profile = next(item for item in manifest["run_profiles"] if item["profile_id"] == "step-1-red")
        profile["argv"].extend(["--mutate", "tests/test_sample.py"])
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        before = sha256_file(self.repo["test_file"])
        result = run_profile(self.path, digest, "step-1-red", self.evidence, self.root)
        self.assertTrue(result["test_files_changed"])
        self.assertNotEqual(result["test_file_hashes_before"], result["test_file_hashes"])
        self.assertNotEqual(sha256_file(self.repo["test_file"]), before)

    def test_build_outputs_under_test_root_are_ignored_by_fingerprints(self) -> None:
        manifest = clone(self.manifest)
        manifest["fingerprints"] = {"algorithm": "sha256", "include": ["tests/**/*.py", "tests/**/*.cs"]}
        for profile in manifest["run_profiles"]:
            profile["argv"].extend(["--write", "tests/obj/Debug/net8.0/Generated.cs"])
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        for phase in ("red", "green", "final"):
            result = run_profile(self.path, digest, "step-1-%s" % phase, self.evidence, self.root)
            self.assertEqual(result["status"], "complete")
            self.assertFalse(result["test_files_changed"])
            self.assertEqual(result["test_file_hashes_before"], result["test_file_hashes"])
            self.assertEqual(list(result["test_file_hashes"]), ["tests/test_sample.py"])
        self.assertTrue((self.root / "tests" / "obj" / "Debug" / "net8.0" / "Generated.cs").is_file())
        summary = reduce_default(manifest, self.evidence, self.repo)
        self.assertEqual(summary["steps"]["step-1"]["status"], "GREEN_OK")
        self.assertEqual(summary["final_verdict"], "FINAL_PASS")

    def test_exit_code_adapter_creates_primary_artifact(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"] = []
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
        manifest["run_profiles"] = [
            {
                "profile_id": "step-1-green",
                "phase": "green",
                "step_id": "step-1",
                "adapter": "exit-code",
                "argv": ["python3", "-c", "import sys; sys.exit(0)"],
                "cwd": ".",
                "required_ids": ["TC-SA-1"],
                "artifact": "typecheck.txt",
                "timeout_seconds": 30,
            }
        ]
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        result = run_profile(self.path, digest, "step-1-green", self.evidence, self.root)
        self.assertEqual(result["status"], "complete")
        self.assertEqual(result["checks"][0]["status"], "passed")
        self.assertEqual(result["checks"][0]["exit_code"], 0)
        self.assertTrue((self.evidence / "typecheck.txt").is_file())
        self.assertEqual(result["adapter_status"], "complete")

    def test_check_only_profiles_with_empty_fingerprints_reach_final_pass(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"] = []
        manifest["checks"] = [
            {
                "check_id": "TC-BV-1",
                "kind": "build_verification",
                "required": True,
                "owner_step": "step-1",
                "covers": ["AC-1"],
                "expected": {"red": "not_applicable", "green": "pass", "final": "pass"},
            }
        ]
        manifest["run_profiles"] = [
            {
                "profile_id": "step-1-%s" % phase,
                "phase": phase,
                "step_id": "step-1",
                "adapter": "exit-code",
                "argv": ["python3", "-c", "import sys; sys.exit(0)"],
                "cwd": ".",
                "required_ids": ["TC-BV-1"],
                "artifact": "%s.txt" % phase,
                "timeout_seconds": 30,
            }
            for phase in ("red", "green", "final")
        ]
        manifest["fingerprints"] = {"algorithm": "sha256", "include": []}
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        for phase in ("red", "green", "final"):
            result = run_profile(self.path, digest, "step-1-%s" % phase, self.evidence, self.root)
            self.assertEqual(result["status"], "complete")
            self.assertEqual(result["test_file_hashes"], {})
        summary = reduce_default(manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "RED_OK")
        self.assertEqual(summary["steps"]["step-1"]["status"], "GREEN_OK")
        self.assertEqual(summary["final_verdict"], "FINAL_PASS")

    def test_broad_artifact_pattern_does_not_capture_snapshot_or_lock(self) -> None:
        manifest = clone(self.manifest)
        for profile in manifest["run_profiles"]:
            profile["artifact_patterns"] = ["*"]
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        result = run_profile(self.path, digest, "step-1-red", self.evidence, self.root)
        paths = {item["path"] for item in result["artifacts"]}
        self.assertFalse(any(path.endswith(".result.json") for path in paths))
        self.assertNotIn(".runner.lock", paths)
        for path in paths:
            self.assertTrue((self.evidence / path).is_file())

    def test_trx_missing_artifact_with_nonzero_exit_records_failed_cases_and_red_ok(self) -> None:
        manifest = clone(self.manifest)
        for profile in manifest["run_profiles"]:
            profile["adapter"] = "trx"
            profile["artifact"] = profile["artifact"].replace(".xml", ".trx")
            profile["artifact_patterns"] = ["*.trx"]
        profile = next(item for item in manifest["run_profiles"] if item["profile_id"] == "step-1-red")
        profile["argv"] = ["python3", "-c", "import sys; sys.exit(1)"]
        write_manifest(self.root, manifest)
        digest = canonical_manifest_hash(manifest)
        result = run_profile(self.path, digest, "step-1-red", self.evidence, self.root)
        self.assertEqual(result["status"], "complete")
        self.assertEqual(result["adapter_status"], "complete")
        self.assertEqual(
            [(item["case_id"], item["status"]) for item in result["cases"]],
            [("TC-001", "failed")],
        )
        self.assertIn("TRX artifact was not produced", result["cases"][0]["note"])
        paths = {item["path"] for item in result["artifacts"]}
        self.assertIn("red.trx", paths)
        self.assertTrue((self.evidence / "red.trx").is_file())
        summary = reduce_default(manifest, self.evidence, self.repo)
        self.assertEqual(summary["profiles"]["step-1-red"]["verdict"], "RED_OK")

    def test_unknown_profile_is_rejected(self) -> None:
        with self.assertRaises(RunnerError):
            run_profile(self.path, self.digest, "missing", self.evidence, self.root)

    def test_requested_phase_and_change_id_must_match(self) -> None:
        with self.assertRaises(RunnerError) as caught:
            run_profile(self.path, self.digest, "step-1-red", self.evidence, self.root, phase="green")
        self.assertIn("requested phase", str(caught.exception))
        with self.assertRaises(RunnerError) as caught:
            run_profile(self.path, self.digest, "step-1-red", self.evidence, self.root, change_id="OTHER")
        self.assertIn("change_id", str(caught.exception))


if __name__ == "__main__":
    unittest.main()
