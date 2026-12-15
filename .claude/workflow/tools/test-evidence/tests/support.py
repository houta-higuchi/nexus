"""Shared fixtures for the test-evidence toolchain tests."""

from __future__ import annotations

import copy
import json
import sys
from pathlib import Path
from typing import Any, Dict, Iterable, List, Optional

TOOLS_DIR = Path(__file__).resolve().parents[1]
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

from common import sha256_file, sha256_text, utc_now  # noqa: E402
from manifest import canonical_manifest_hash  # noqa: E402

EMITTER = r'''"""Write a JUnit report and fail unless the runner has published a running snapshot."""

import argparse
import json
from pathlib import Path


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", required=True)
    parser.add_argument("--status", choices=["passed", "failed"], required=True)
    parser.add_argument("--name", default="test_case_one")
    parser.add_argument("--classname", default="sample")
    parser.add_argument("--mutate")
    parser.add_argument("--write")
    args = parser.parse_args()

    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    snapshots = sorted(out.parent.glob("*.result.json"))
    if not snapshots:
        raise SystemExit("runner did not publish an initial result snapshot")
    running = False
    for snapshot in snapshots:
        try:
            data = json.loads(snapshot.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            continue
        if data.get("status") == "running":
            running = True
            break
    if not running:
        raise SystemExit("runner published no running result snapshot before the command")

    failure = (
        '      <failure message="expected red">boom</failure>\n'
        if args.status == "failed"
        else ""
    )
    xml = (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        '<testsuite name="sample" tests="1" failures="%d" errors="0" skipped="0">\n'
        '    <testcase classname="%s" name="%s" time="0.01">\n'
        "%s"
        "    </testcase>\n"
        "</testsuite>\n"
    ) % (1 if args.status == "failed" else 0, args.classname, args.name, failure)
    out.write_text(xml, encoding="utf-8")

    if args.write:
        target = Path(args.write)
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text("// generated build output\n", encoding="utf-8")

    if args.mutate:
        target = Path(args.mutate)
        target.write_text(target.read_text(encoding="utf-8") + "\n# mutated by test command\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
'''


def write_text(path: Path, text: str) -> Path:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8")
    return path


def write_json(path: Path, value: Any) -> Path:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    return path


def prepare_repo(root: Path, test_cases_text: str = "# Test cases\n\n- TC-001\n") -> Dict[str, Any]:
    root.mkdir(parents=True, exist_ok=True)
    docs = write_text(root / "docs" / "test-cases.md", test_cases_text)
    write_text(root / "tests" / "test_sample.py", "def test_case_one():\n    assert True\n")
    write_text(root / "tools" / "emit_junit.py", EMITTER)
    return {
        "root": root,
        "test_cases_path": docs,
        "test_cases_sha256": sha256_file(docs),
        "test_file": root / "tests" / "test_sample.py",
    }


def default_case() -> Dict[str, Any]:
    return {
        "case_id": "TC-001",
        "kind": "unit",
        "required": True,
        "owner_step": "step-1",
        "covers": ["FR-1", "AC-1"],
        "test_file": "tests/test_sample.py",
        "selectors": ["sample::test_case_one"],
        "expected": {"red": "fail", "green": "pass", "final": "pass"},
    }


def default_profiles(phases: Iterable[str] = ("red", "green", "final")) -> List[Dict[str, Any]]:
    profiles = []
    for phase in phases:
        profiles.append(
            {
                "profile_id": "step-1-%s" % phase,
                "phase": phase,
                "step_id": "step-1",
                "adapter": "junit-xml",
                "argv": [
                    "python3",
                    "tools/emit_junit.py",
                    "--out",
                    "{{evidence_dir}}/%s.xml" % phase,
                    "--status",
                    "failed" if phase == "red" else "passed",
                ],
                "cwd": ".",
                "required_ids": ["TC-001"],
                "artifact": "%s.xml" % phase,
                "artifact_patterns": ["*.xml"],
                "timeout_seconds": 30,
            }
        )
    return profiles


def default_manifest(
    repo: Dict[str, Any],
    *,
    cases: Optional[List[Dict[str, Any]]] = None,
    checks: Optional[List[Dict[str, Any]]] = None,
    profiles: Optional[List[Dict[str, Any]]] = None,
    mode: str = "full",
) -> Dict[str, Any]:
    return {
        "manifest_version": 1,
        "change_id": "ARCH-CHG-TEST",
        "mode": mode,
        "source": {
            "test_cases_path": repo["test_cases_path"].relative_to(repo["root"]).as_posix(),
            "test_cases_sha256": repo["test_cases_sha256"],
        },
        "cases": cases if cases is not None else [default_case()],
        "checks": checks if checks is not None else [],
        "run_profiles": profiles if profiles is not None else default_profiles(),
        "fingerprints": {"algorithm": "sha256", "include": ["tests/*.py"]},
    }


def write_manifest(root: Path, manifest: Dict[str, Any], name: str = "test-manifest.json") -> Path:
    return write_json(root / name, manifest)


def clone(value: Any) -> Any:
    return copy.deepcopy(value)


def make_result(
    repo: Dict[str, Any],
    evidence_dir: Path,
    manifest: Dict[str, Any],
    profile: Dict[str, Any],
    *,
    run_id: str,
    started_at: str,
    status: str = "complete",
    case_results: Optional[List[Dict[str, Any]]] = None,
    check_results: Optional[List[Dict[str, Any]]] = None,
    adapter_issues: Optional[List[Dict[str, Any]]] = None,
    before: Optional[Dict[str, str]] = None,
    after: Optional[Dict[str, str]] = None,
    test_files_changed: bool = False,
    artifact_text: Optional[str] = None,
    artifact_hashes_valid: bool = True,
    extra_artifacts: Optional[List[str]] = None,
    adapter_status: str = "complete",
) -> Dict[str, Any]:
    evidence_dir = evidence_dir.resolve()
    evidence_dir.mkdir(parents=True, exist_ok=True)
    manifest_path = repo["root"] / "test-manifest.json"
    if not manifest_path.exists():
        write_manifest(repo["root"], manifest)
    manifest_sha = canonical_manifest_hash(manifest)
    profile_artifact = profile["artifact"]
    primary = evidence_dir / profile_artifact
    write_text(primary, artifact_text if artifact_text is not None else "<testsuite/>\n")
    stdout_path = evidence_dir / (profile_artifact + ".stdout.log")
    stderr_path = evidence_dir / (profile_artifact + ".stderr.log")
    write_text(stdout_path, "stdout\n")
    write_text(stderr_path, "stderr\n")

    if before is None:
        before = {"tests/test_sample.py": sha256_file(repo["test_file"])}
    if after is None:
        after = dict(before)

    artifacts = []
    for relative in [profile_artifact, stdout_path.name, stderr_path.name] + list(extra_artifacts or []):
        path = evidence_dir / relative
        if path.is_file():
            digest = sha256_file(path)
            if not artifact_hashes_valid and relative == profile_artifact:
                digest = "0" * 64
            artifacts.append({"path": relative, "sha256": digest})

    argv = [arg.replace("{{evidence_dir}}", str(evidence_dir)) for arg in profile["argv"]]
    result = {
        "result_version": 1,
        "run_id": run_id,
        "change_id": manifest["change_id"],
        "profile_id": profile["profile_id"],
        "phase": profile["phase"],
        "step_id": profile["step_id"],
        "status": status,
        "started_at": started_at,
        "finished_at": started_at,
        "manifest_sha256": manifest_sha,
        "approved_manifest_sha256": manifest_sha,
        "argv": argv,
        "cwd": profile["cwd"],
        "exit_code": 0 if status == "complete" else None,
        "timed_out": status == "aborted",
        "adapter": profile["adapter"],
        "adapter_status": adapter_status if status == "complete" else None,
        "cases": case_results if case_results is not None else [],
        "checks": check_results if check_results is not None else [],
        "adapter_issues": adapter_issues or [],
        "test_file_hashes_before": before,
        "test_file_hashes": after,
        "test_files_changed": test_files_changed,
        "artifacts": artifacts,
        "runner": {"version": "1", "sha256": "1" * 64},
    }
    write_json(evidence_dir / ("%s.result.json" % run_id), result)
    return result


def case_result(case_id: str, status: str, **extra: Any) -> Dict[str, Any]:
    value = {"case_id": case_id, "status": status, "retries": 0, "duration_ms": 1}
    value.update(extra)
    return value


def check_result(check_id: str, status: str, **extra: Any) -> Dict[str, Any]:
    value = {"check_id": check_id, "status": status, "retries": 0, "exit_code": 0 if status == "passed" else 1}
    value.update(extra)
    return value


def result_for_phase(
    repo: Dict[str, Any],
    evidence_dir: Path,
    manifest: Dict[str, Any],
    phase: str,
    *,
    status: str = "passed",
    started_at: Optional[str] = None,
    run_id: Optional[str] = None,
) -> Dict[str, Any]:
    profile = next(item for item in manifest["run_profiles"] if item["phase"] == phase)
    phase_order = {"red": "2026-01-01T00:00:00Z", "green": "2026-01-01T00:01:00Z", "final": "2026-01-01T00:02:00Z"}
    return make_result(
        repo,
        evidence_dir,
        manifest,
        profile,
        run_id=run_id or ("run-%s" % phase),
        started_at=started_at or phase_order[phase],
        case_results=[case_result("TC-001", status)],
    )


def reduce_default(
    manifest: Dict[str, Any],
    evidence_dir: Path,
    repo: Dict[str, Any],
    approved: Optional[str] = None,
) -> Dict[str, Any]:
    from reducer import reduce_evidence

    digest = canonical_manifest_hash(manifest)
    return reduce_evidence(manifest, digest, approved or digest, evidence_dir, repo["root"])
