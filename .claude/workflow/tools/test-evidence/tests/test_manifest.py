from __future__ import annotations

import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from support import TOOLS_DIR, clone, default_case, default_manifest, default_profiles, prepare_repo, write_json, write_manifest

from common import sha256_file
from manifest import (
    ManifestError,
    canonical_manifest_hash,
    freeze_manifest,
    load_manifest,
    validate_manifest,
)


class ManifestTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.repo = prepare_repo(self.root)
        self.manifest = default_manifest(self.repo)
        self.path = write_manifest(self.root, self.manifest)

    def tearDown(self) -> None:
        self.temp.cleanup()

    def assert_invalid(self, manifest) -> str:
        with self.assertRaises(ManifestError) as caught:
            validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])
        return str(caught.exception)

    def check_manifest(self, kind: str, check_id: str = "TC-SA-1", fingerprints=None):
        manifest = clone(self.manifest)
        manifest["cases"] = []
        manifest["checks"] = [
            {
                "check_id": check_id,
                "kind": kind,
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
                "required_ids": [check_id],
                "artifact": "%s.txt" % phase,
                "timeout_seconds": 30,
            }
            for phase in ("red", "green", "final")
        ]
        manifest["fingerprints"] = {
            "algorithm": "sha256",
            "include": [] if fingerprints is None else fingerprints,
        }
        return manifest

    def test_default_manifest_is_valid_and_hash_is_stable(self) -> None:
        validate_manifest(self.manifest, self.root, test_cases_path=self.repo["test_cases_path"])
        first = canonical_manifest_hash(self.manifest)
        second = canonical_manifest_hash(clone(self.manifest))
        self.assertEqual(first, second)
        self.assertEqual(len(first), 64)

    def test_canonical_hash_ignores_approval_metadata(self) -> None:
        baseline = canonical_manifest_hash(self.manifest)
        changed = clone(self.manifest)
        changed["approval"] = {"approved_by": "human", "approved_at": "2026-01-01"}
        changed["manifest_sha256"] = "0" * 64
        self.assertEqual(baseline, canonical_manifest_hash(changed))

    def test_freeze_updates_test_cases_hash(self) -> None:
        frozen = clone(self.manifest)
        frozen["source"]["test_cases_sha256"] = "0" * 64
        updated = freeze_manifest(frozen, self.root)
        self.assertEqual(updated["source"]["test_cases_sha256"], sha256_file(self.repo["test_cases_path"]))
        validate_manifest(updated, self.root, test_cases_path=self.repo["test_cases_path"])

    def test_hash_cli_round_trip(self) -> None:
        from manifest import main as manifest_main

        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = manifest_main(["hash", "--manifest", str(self.path), "--repo-root", str(self.root)])
        self.assertEqual(code, 0)
        payload = json.loads(output.getvalue())
        self.assertEqual(payload["manifest_sha256"], canonical_manifest_hash(self.manifest))

    def test_unknown_top_level_adapter_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["run_profiles"][0]["adapter"] = "pytest-json"
        message = self.assert_invalid(manifest)
        self.assertIn("unregistered adapter", message)

    def test_duplicate_case_id_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        duplicate = clone(default_case())
        duplicate["selectors"] = ["sample::other"]
        manifest["cases"].append(duplicate)
        message = self.assert_invalid(manifest)
        self.assertIn("duplicate case/check id", message)

    def test_duplicate_selector_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        duplicate = clone(default_case())
        duplicate["case_id"] = "TC-002"
        manifest["cases"].append(duplicate)
        message = self.assert_invalid(manifest)
        self.assertIn("duplicate selector", message)

    def test_missing_cwd_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["run_profiles"][0]["cwd"] = "does-not-exist"
        message = self.assert_invalid(manifest)
        self.assertIn("cwd does not exist", message)

    def test_required_case_must_be_referenced_by_a_profile(self) -> None:
        manifest = clone(self.manifest)
        extra = clone(default_case())
        extra["case_id"] = "TC-002"
        extra["selectors"] = ["sample::other"]
        manifest["cases"].append(extra)
        message = self.assert_invalid(manifest)
        self.assertIn("required id TC-002 is not referenced", message)

    def test_artifact_escape_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["run_profiles"][0]["artifact"] = "../outside.xml"
        message = self.assert_invalid(manifest)
        self.assertIn("escapes", message)

    def test_test_file_escape_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["test_file"] = "../outside.py"
        message = self.assert_invalid(manifest)
        self.assertIn("escapes", message)

    def test_test_cases_hash_mismatch_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["source"]["test_cases_sha256"] = "0" * 64
        message = self.assert_invalid(manifest)
        self.assertIn("does not match", message)

    def test_exit_code_requires_exactly_one_check(self) -> None:
        manifest = clone(self.manifest)
        manifest["checks"] = [
            {
                "check_id": "TC-SA-1",
                "kind": "static_analysis",
                "required": True,
                "owner_step": "step-1",
                "covers": ["AC-1"],
                "expected": {"red": "not_applicable", "green": "pass", "final": "pass"},
            },
            {
                "check_id": "TC-SA-2",
                "kind": "static_analysis",
                "required": True,
                "owner_step": "step-1",
                "covers": ["AC-1"],
                "expected": {"red": "not_applicable", "green": "pass", "final": "pass"},
            },
        ]
        manifest["run_profiles"] = [
            {
                "profile_id": "step-1-green",
                "phase": "green",
                "step_id": "step-1",
                "adapter": "exit-code",
                "argv": ["python3", "-c", "raise SystemExit(0)"],
                "cwd": ".",
                "required_ids": ["TC-SA-1", "TC-SA-2"],
                "artifact": "green.txt",
                "timeout_seconds": 30,
            }
        ]
        message = self.assert_invalid(manifest)
        self.assertIn("exactly one check", message)

    def test_unknown_manifest_field_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["unexpected"] = True
        message = self.assert_invalid(manifest)
        self.assertIn("unknown fields", message)

    def test_unknown_profile_field_is_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["run_profiles"][0]["shell"] = True
        message = self.assert_invalid(manifest)
        self.assertIn("unknown fields", message)

    def test_manual_and_unknown_case_kinds_are_rejected(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["kind"] = "manual"
        message = self.assert_invalid(manifest)
        self.assertIn("invalid kind", message)
        self.assertIn("unit, integration", message)

        manifest = clone(self.manifest)
        manual = clone(default_case())
        manual["case_id"] = "TC-U-2"
        manual["kind"] = "manual"
        manual["required"] = False
        manual["selectors"] = ["sample::manual"]
        manifest["cases"].append(manual)
        message = self.assert_invalid(manifest)
        self.assertIn("invalid kind", message)

        for kind in ("browser", "e2e", "static_analysis", "build_verification", "typecheck"):
            with self.subTest(kind=kind):
                manifest = clone(self.manifest)
                manifest["cases"][0]["kind"] = kind
                self.assertIn("invalid kind", self.assert_invalid(manifest))

    def test_integration_case_is_valid_with_junit_xml(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["kind"] = "integration"
        validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

    def test_check_kinds_accept_three_check_types(self) -> None:
        for kind, check_id in (
            ("static_analysis", "TC-SA-1"),
            ("build_verification", "TC-BV-1"),
            ("integration", "TC-I-1"),
        ):
            with self.subTest(kind=kind):
                manifest = self.check_manifest(kind, check_id)
                validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

    def test_check_kind_rejects_case_and_manual_kinds(self) -> None:
        for kind in ("unit", "manual", "typecheck", "build", "docs"):
            with self.subTest(kind=kind):
                manifest = self.check_manifest(kind)
                message = self.assert_invalid(manifest)
                self.assertIn("invalid kind", message)

    def test_case_expected_red_rejects_not_applicable(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["expected"]["red"] = "not_applicable"
        message = self.assert_invalid(manifest)
        self.assertIn("expected.red", message)

    def test_expected_green_and_final_must_be_pass(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["expected"]["green"] = "fail"
        self.assertIn("expected.green must be pass", self.assert_invalid(manifest))

        manifest = clone(self.manifest)
        manifest["cases"][0]["expected"]["final"] = "not_applicable"
        self.assertIn("expected.final must be pass", self.assert_invalid(manifest))

        manifest = self.check_manifest("static_analysis")
        manifest["checks"][0]["expected"]["green"] = "not_applicable"
        self.assertIn("expected.green must be pass", self.assert_invalid(manifest))

    def test_adapter_and_item_kind_are_coupled(self) -> None:
        manifest = self.check_manifest("static_analysis")
        manifest["run_profiles"][0]["adapter"] = "junit-xml"
        self.assertIn("must require cases only", self.assert_invalid(manifest))

        manifest = self.check_manifest("static_analysis")
        manifest["run_profiles"][0]["adapter"] = "trx"
        self.assertIn("must require cases only", self.assert_invalid(manifest))

        manifest = clone(self.manifest)
        manifest["run_profiles"][0]["adapter"] = "exit-code"
        self.assertIn("must require checks only", self.assert_invalid(manifest))

    def test_trx_adapter_accepts_cases(self) -> None:
        manifest = clone(self.manifest)
        for profile in manifest["run_profiles"]:
            profile["adapter"] = "trx"
        validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

    def test_fingerprint_patterns_cover_nonexistent_test_files(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["test_file"] = "tests/nested/test_future.py"
        manifest["fingerprints"]["include"] = ["tests/**/*.py"]
        self.assertFalse((self.root / "tests" / "nested" / "test_future.py").exists())
        validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

        manifest["cases"][0]["test_file"] = "tests/test_future.py"
        validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

        manifest["cases"][0]["test_file"] = "aspnet-core/modules/iam/test/Nexus.Iam.Tests/TestSupport/TrxTestRunner.cs"
        manifest["fingerprints"]["include"] = ["aspnet-core/modules/iam/test/Nexus.Iam.Tests/**/*.cs"]
        self.assertFalse((self.root / manifest["cases"][0]["test_file"]).exists())
        validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

    def test_fingerprint_single_star_does_not_cross_directories(self) -> None:
        manifest = clone(self.manifest)
        manifest["cases"][0]["test_file"] = "tests/nested/test_future.py"
        manifest["fingerprints"]["include"] = ["tests/*.py"]
        self.assertIn("fingerprints.include does not cover", self.assert_invalid(manifest))

        manifest["cases"][0]["test_file"] = "tests/test_future.py"
        manifest["fingerprints"]["include"] = ["tests/*/*.py"]
        self.assertIn("fingerprints.include does not cover", self.assert_invalid(manifest))

    def test_profile_must_not_mix_required_item_kinds(self) -> None:
        manifest = clone(self.manifest)
        integration_case = clone(default_case())
        integration_case["case_id"] = "TC-I-2"
        integration_case["kind"] = "integration"
        integration_case["selectors"] = ["sample::integration"]
        manifest["cases"].append(integration_case)
        for profile in manifest["run_profiles"]:
            profile["required_ids"] = ["TC-001", "TC-I-2"]
        message = self.assert_invalid(manifest)
        self.assertIn("must not mix required item kinds", message)

    def test_fingerprints_include_must_cover_case_test_files(self) -> None:
        manifest = clone(self.manifest)
        manifest["fingerprints"]["include"] = ["other/*.py"]
        message = self.assert_invalid(manifest)
        self.assertIn("fingerprints.include does not cover", message)

        manifest = clone(self.manifest)
        manifest["fingerprints"]["include"] = []
        self.assertIn("fingerprints.include does not cover", self.assert_invalid(manifest))

    def test_checks_only_manifest_allows_empty_fingerprints(self) -> None:
        manifest = self.check_manifest("build_verification", "TC-BV-1")
        validate_manifest(manifest, self.root, test_cases_path=self.repo["test_cases_path"])

    def test_manifest_must_be_object(self) -> None:
        path = write_json(self.root / "bad.json", [])
        with self.assertRaises(ManifestError):
            load_manifest(path)

    def test_json_schemas_are_valid_json_and_pin_core_versions(self) -> None:
        schema_dir = TOOLS_DIR.parents[1] / "schemas"
        manifest_schema = json.loads((schema_dir / "test-manifest.schema.json").read_text(encoding="utf-8"))
        result_schema = json.loads((schema_dir / "test-run-result.schema.json").read_text(encoding="utf-8"))
        self.assertEqual(manifest_schema["properties"]["manifest_version"]["const"], 1)
        self.assertEqual(result_schema["properties"]["result_version"]["const"], 1)
        self.assertIn("run_profiles", manifest_schema["required"])
        self.assertIn("status", result_schema["required"])
        self.assertIn("running", result_schema["properties"]["status"]["enum"])
        self.assertEqual(
            manifest_schema["$defs"]["case"]["properties"]["kind"]["enum"],
            ["unit", "integration"],
        )
        self.assertEqual(
            manifest_schema["$defs"]["check"]["properties"]["kind"]["enum"],
            ["integration", "static_analysis", "build_verification"],
        )
        self.assertEqual(
            manifest_schema["$defs"]["caseExpected"]["properties"]["red"]["enum"],
            ["fail", "pass"],
        )
        self.assertEqual(
            manifest_schema["$defs"]["checkExpected"]["properties"]["red"]["enum"],
            ["fail", "pass", "not_applicable"],
        )


if __name__ == "__main__":
    unittest.main()
