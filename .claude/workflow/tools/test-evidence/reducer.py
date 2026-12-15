"""Validate run-result snapshots and produce deterministic evidence summaries."""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Any, Dict, Iterable, List, Optional, Sequence, Set, Tuple

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import (  # noqa: E402
    SUMMARY_VERSION,
    atomic_write_json,
    canonical_json_bytes,
    dump_stdout,
    latest_by_started_at,
    load_json,
    safe_join,
    sha256_bytes,
    sha256_file,
)
from manifest import (  # noqa: E402
    ManifestError,
    canonical_manifest_hash,
    load_manifest,
    resolve_test_cases_path,
    validate_manifest,
)


class ReducerError(Exception):
    pass


def _error(kind: str, message: str) -> Dict[str, str]:
    return {"kind": kind, "message": message}


def _result_sha256(result: Dict[str, Any]) -> str:
    body = {key: value for key, value in result.items() if key != "result_sha256"}
    return sha256_bytes(canonical_json_bytes(body))


def _result_items(result: Dict[str, Any]) -> Tuple[Dict[str, Dict[str, Any]], List[Dict[str, str]]]:
    items: Dict[str, Dict[str, Any]] = {}
    errors: List[Dict[str, str]] = []
    for key, id_key in (("cases", "case_id"), ("checks", "check_id")):
        values = result.get(key)
        if not isinstance(values, list):
            errors.append(_error("blocked", "%s must be a list" % key))
            continue
        for item in values:
            if not isinstance(item, dict):
                errors.append(_error("blocked", "%s contains a non-object item" % key))
                continue
            item_id = item.get(id_key)
            if not isinstance(item_id, str) or not item_id:
                errors.append(_error("blocked", "%s item missing %s" % (key, id_key)))
                continue
            if item_id in items:
                errors.append(_error("blocked", "duplicate result id: %s" % item_id))
                continue
            items[item_id] = item
    return items, errors


def _expected_argv(profile: Dict[str, Any], evidence_dir: Path) -> List[str]:
    return [arg.replace("{{evidence_dir}}", str(evidence_dir)) for arg in profile["argv"]]


def _artifact_errors(result: Dict[str, Any], evidence_dir: Path, primary: str) -> List[Dict[str, str]]:
    errors: List[Dict[str, str]] = []
    artifacts = result.get("artifacts")
    if not isinstance(artifacts, list) or not artifacts:
        return [_error("blocked", "result has no artifacts")]
    paths = {artifact.get("path") for artifact in artifacts if isinstance(artifact, dict)}
    if primary not in paths:
        errors.append(_error("blocked", "primary artifact is missing from result: %s" % primary))
    for artifact in artifacts:
        if not isinstance(artifact, dict):
            errors.append(_error("blocked", "artifact entry must be an object"))
            continue
        path_value = artifact.get("path")
        hash_value = artifact.get("sha256")
        if not isinstance(path_value, str) or not isinstance(hash_value, str):
            errors.append(_error("blocked", "artifact entry missing path/sha256"))
            continue
        try:
            path = safe_join(evidence_dir, path_value)
        except ValueError:
            errors.append(_error("blocked", "artifact path escapes evidence directory: %s" % path_value))
            continue
        if not path.is_file():
            errors.append(_error("blocked", "artifact missing: %s" % path_value))
            continue
        if sha256_file(path) != hash_value:
            errors.append(_error("blocked", "artifact hash mismatch: %s" % path_value))
    return errors


def _profile_result(
    profile: Dict[str, Any],
    result: Optional[Dict[str, Any]],
    manifest: Dict[str, Any],
    manifest_sha256: str,
    approved_manifest_sha256: str,
    evidence_dir: Path,
    repo_root: Path,
) -> Tuple[str, List[Dict[str, str]], Optional[Dict[str, Any]]]:
    if result is None:
        return "INCOMPLETE", [_error("incomplete", "no result for profile %s" % profile["profile_id"])], None
    if result.get("status") != "complete":
        return "INCOMPLETE", [_error("incomplete", "latest run is %s" % result.get("status"))], result

    errors: List[Dict[str, str]] = []
    if result.get("result_version") != 1:
        errors.append(_error("blocked", "unsupported result_version"))
    if not isinstance(result.get("run_id"), str) or not result.get("run_id"):
        errors.append(_error("blocked", "missing run_id"))
    if result.get("change_id") != manifest["change_id"]:
        errors.append(_error("blocked", "change_id mismatch"))
    if result.get("profile_id") != profile["profile_id"]:
        errors.append(_error("blocked", "profile_id mismatch"))
    if result.get("phase") != profile["phase"]:
        errors.append(_error("blocked", "phase mismatch"))
    if result.get("step_id") != profile["step_id"]:
        errors.append(_error("blocked", "step_id mismatch"))
    if result.get("adapter") != profile["adapter"]:
        errors.append(_error("blocked", "adapter mismatch"))
    if result.get("manifest_sha256") != manifest_sha256:
        errors.append(_error("blocked", "manifest_sha256 mismatch"))
    if result.get("approved_manifest_sha256") != approved_manifest_sha256:
        errors.append(_error("blocked", "approved_manifest_sha256 mismatch"))
    if result.get("argv") != _expected_argv(profile, evidence_dir):
        errors.append(_error("blocked", "argv does not match approved profile"))
    if result.get("cwd") != profile["cwd"]:
        errors.append(_error("blocked", "cwd does not match approved profile"))
    artifact_errors = _artifact_errors(result, evidence_dir, profile["artifact"])
    errors.extend(artifact_errors)
    if result.get("adapter_status") != "complete":
        errors.append(_error("blocked", "adapter_status is not complete"))
    if result.get("adapter_issues"):
        errors.append(_error("blocked", "adapter reported issues"))
    if result.get("test_files_changed"):
        errors.append(_error("failure", "test files changed while the profile was running"))
    before = result.get("test_file_hashes_before")
    after = result.get("test_file_hashes")
    if not isinstance(before, dict) or not isinstance(after, dict):
        errors.append(_error("blocked", "test file hash snapshots are missing"))
        after = {}
    elif before != after:
        errors.append(_error("failure", "test file hashes differ before/after the run"))
    if not after and manifest.get("cases"):
        errors.append(_error("blocked", "no test file fingerprints recorded"))
    required_test_files = {
        item.get("test_file")
        for item in manifest.get("cases", [])
        if item.get("case_id") in profile["required_ids"] and item.get("test_file")
    }
    for test_file in sorted(required_test_files):
        if test_file not in after:
            errors.append(_error("blocked", "test file fingerprint missing: %s" % test_file))

    items, item_errors = _result_items(result)
    errors.extend(item_errors)
    required = set(profile["required_ids"])
    actual = set(items)
    missing = sorted(required - actual)
    extra = sorted(actual - required)
    if missing:
        errors.append(_error("blocked", "missing required results: %s" % ", ".join(missing)))
    if extra:
        errors.append(_error("blocked", "unknown case/check ids: %s" % ", ".join(extra)))

    if not any(item["kind"] == "blocked" for item in errors):
        manifest_items = {
            (item.get("case_id") or item.get("check_id")): item
            for item in list(manifest.get("cases", [])) + list(manifest.get("checks", []))
        }
        for item_id in sorted(required & actual):
            item = items[item_id]
            manifest_item = manifest_items.get(item_id)
            expected = None
            if manifest_item is not None and isinstance(manifest_item.get("expected"), dict):
                expected = manifest_item["expected"].get(profile["phase"])
            status = item.get("status")
            if status not in {"passed", "failed", "skipped", "blocked", "unverified"}:
                errors.append(_error("blocked", "%s has invalid status %r" % (item_id, status)))
                continue
            if expected == "pass" and status != "passed":
                errors.append(_error("failure", "%s expected passed, got %s" % (item_id, status)))
            elif expected == "fail" and status != "failed":
                errors.append(_error("failure", "%s expected failed (red), got %s" % (item_id, status)))
            elif expected == "not_applicable":
                continue
            if item.get("retries", 0) and status == "passed":
                errors.append(_error("failure", "%s passed only after retries" % item_id))

    if any(item["kind"] == "blocked" for item in errors):
        verdict = "BLOCKED"
    elif errors:
        verdict = "RED_INVALID" if profile["phase"] == "red" else "FAIL"
    elif profile["phase"] == "red":
        verdict = "RED_OK"
    elif profile["phase"] == "green":
        verdict = "GREEN_OK"
    else:
        verdict = "PASS"
    return verdict, errors, result


def _combine(verdicts: Iterable[str], ok: str, red: bool = False) -> str:
    values = list(verdicts)
    if not values:
        return "INCOMPLETE"
    if any(value == "BLOCKED" for value in values):
        return "BLOCKED"
    if any(value in {"INCOMPLETE", "MISSING"} for value in values):
        return "INCOMPLETE"
    if any(value != ok for value in values):
        return "RED_INVALID" if red else "FAIL"
    return ok


def _latest_result_for_profile(results: Sequence[Dict[str, Any]]) -> Optional[Dict[str, Any]]:
    return latest_by_started_at(results)


def _fingerprint_equal(left: Optional[Dict[str, Any]], right: Optional[Dict[str, Any]]) -> bool:
    if left is None or right is None:
        return False
    return left.get("test_file_hashes") == right.get("test_file_hashes")


def _progress(manifest: Dict[str, Any], latest_results: Dict[str, Dict[str, Any]]) -> Dict[str, Any]:
    required: Set[str] = set()
    for item in list(manifest.get("cases", [])) + list(manifest.get("checks", [])):
        if item.get("required"):
            item_id = item.get("case_id") or item.get("check_id")
            if item_id:
                required.add(item_id)

    observed: Dict[str, str] = {}
    for result in sorted(latest_results.values(), key=lambda item: (item.get("started_at") or "", item.get("run_id") or "")):
        for key, id_key in (("cases", "case_id"), ("checks", "check_id")):
            for item in result.get(key, []):
                item_id = item.get(id_key)
                if item_id in required:
                    observed[item_id] = item.get("status") or "unverified"

    counts: Dict[str, int] = {"passed": 0, "failed": 0, "skipped": 0, "blocked": 0, "unverified": 0}
    for status in observed.values():
        if status in counts:
            counts[status] += 1
    return {
        "required": len(required),
        "observed": len(observed),
        "missing": max(0, len(required) - len(observed)),
        **counts,
    }


def reduce_evidence(
    manifest: Dict[str, Any],
    manifest_sha256: str,
    approved_manifest_sha256: str,
    evidence_dir: Path,
    repo_root: Path,
) -> Dict[str, Any]:
    if manifest_sha256 != approved_manifest_sha256:
        raise ReducerError("manifest hash does not match the approved hash")
    evidence_dir = evidence_dir.resolve()
    repo_root = repo_root.resolve()

    all_results: List[Dict[str, Any]] = []
    for path in sorted(evidence_dir.glob("*.result.json")):
        try:
            value = load_json(path)
        except (OSError, ValueError):
            continue
        if isinstance(value, dict):
            all_results.append(value)

    by_profile: Dict[str, List[Dict[str, Any]]] = {}
    for result in all_results:
        profile_id = result.get("profile_id")
        if isinstance(profile_id, str):
            by_profile.setdefault(profile_id, []).append(result)

    profiles: Dict[str, Dict[str, Any]] = {}
    latest_results: Dict[str, Dict[str, Any]] = {}
    blockers: List[str] = []
    profile_order = [profile["profile_id"] for profile in manifest["run_profiles"]]
    missing_profiles = set(profile_order) - set(by_profile)
    unknown_profiles = set(by_profile) - set(profile_order)
    for profile_id in sorted(unknown_profiles):
        blockers.append("result for unknown profile: %s" % profile_id)

    for profile in manifest["run_profiles"]:
        profile_id = profile["profile_id"]
        latest = _latest_result_for_profile(by_profile.get(profile_id, []))
        if latest is not None:
            latest_results[profile_id] = latest
        verdict, errors, result = _profile_result(
            profile,
            latest,
            manifest,
            manifest_sha256,
            approved_manifest_sha256,
            evidence_dir,
            repo_root,
        )
        profiles[profile_id] = {
            "status": (result or {}).get("status", "missing"),
            "verdict": verdict,
            "run_id": (result or {}).get("run_id"),
            "started_at": (result or {}).get("started_at"),
            "result_sha256": _result_sha256(result) if result else None,
            "errors": errors,
        }
        blockers.extend("%s: %s" % (profile_id, error["message"]) for error in errors)

    steps: Dict[str, Dict[str, Any]] = {}
    step_ids = sorted({profile["step_id"] for profile in manifest["run_profiles"]})
    for step_id in step_ids:
        red_profiles = [p for p in manifest["run_profiles"] if p["step_id"] == step_id and p["phase"] == "red"]
        green_profiles = [p for p in manifest["run_profiles"] if p["step_id"] == step_id and p["phase"] == "green"]
        red_verdicts = [profiles[p["profile_id"]]["verdict"] for p in red_profiles]
        green_verdicts = [profiles[p["profile_id"]]["verdict"] for p in green_profiles]
        red_verdict = _combine(red_verdicts, "RED_OK", red=True)
        green_verdict = _combine(green_verdicts, "GREEN_OK")
        step_errors: List[Dict[str, str]] = []

        red_fingerprint = None
        green_fingerprint = None
        if red_profiles:
            red_results = [latest_results.get(p["profile_id"]) for p in red_profiles]
            if all(red_results):
                red_fingerprint = red_results[0]
        if green_profiles:
            green_results = [latest_results.get(p["profile_id"]) for p in green_profiles]
            if all(green_results):
                green_fingerprint = green_results[0]
        if red_fingerprint and green_fingerprint and not _fingerprint_equal(red_fingerprint, green_fingerprint):
            step_errors.append(_error("failure", "red/green test file fingerprints differ"))
            if green_verdict == "GREEN_OK":
                green_verdict = "FAIL"

        if red_verdict == "RED_OK" and green_verdict == "GREEN_OK":
            status = "GREEN_OK"
        elif red_verdict == "BLOCKED" or green_verdict == "BLOCKED":
            status = "BLOCKED"
        elif red_verdict == "INCOMPLETE" or green_verdict == "INCOMPLETE":
            status = "INCOMPLETE"
        elif green_verdict == "FAIL":
            status = "FAIL"
        else:
            status = "RED_INVALID"
        steps[step_id] = {
            "red_verdict": red_verdict,
            "green_verdict": green_verdict,
            "status": status,
            "errors": step_errors,
        }
        blockers.extend("%s: %s" % (step_id, error["message"]) for error in step_errors)

    final_profiles = [p for p in manifest["run_profiles"] if p["phase"] == "final"]
    final_verdicts = [profiles[p["profile_id"]]["verdict"] for p in final_profiles]
    final_profiles_ok = bool(final_profiles) and all(value == "PASS" for value in final_verdicts)
    all_steps_green = all(step["status"] == "GREEN_OK" for step in steps.values()) and bool(steps)
    final_errors: List[str] = []
    if not final_profiles:
        final_errors.append("no final profiles are defined")
    if not all_steps_green:
        final_errors.append("not all steps are GREEN_OK")
    latest_final = None
    latest_green = None
    if final_profiles:
        candidates = [latest_results.get(p["profile_id"]) for p in final_profiles]
        candidates = [item for item in candidates if item]
        latest_final = latest_by_started_at(candidates)
        green_candidates = [
            latest_results.get(p["profile_id"])
            for p in manifest["run_profiles"]
            if p["phase"] == "green" and latest_results.get(p["profile_id"])
        ]
        latest_green = latest_by_started_at([item for item in green_candidates if item])
        if latest_final and latest_green:
            if (latest_final.get("started_at") or "") <= (latest_green.get("started_at") or ""):
                final_errors.append("final run is not later than the latest green run")
            if not _fingerprint_equal(latest_final, latest_green):
                final_errors.append("final test file fingerprints differ from green")

    if unknown_profiles:
        final_verdict = "BLOCKED"
    elif final_profiles_ok and all_steps_green and not final_errors:
        final_verdict = "FINAL_PASS"
    elif any(value == "BLOCKED" for value in final_verdicts) or any(
        profile["verdict"] == "BLOCKED" for profile in profiles.values()
    ) or any(error["kind"] == "blocked" for step in steps.values() for error in step["errors"]):
        final_verdict = "BLOCKED"
    elif any(value in {"INCOMPLETE", "MISSING"} for value in final_verdicts) or not all_steps_green:
        final_verdict = "INCOMPLETE"
    elif final_errors:
        final_verdict = "FAIL"
    else:
        final_verdict = "FAIL"

    progress = _progress(manifest, latest_results)
    latest_result = latest_by_started_at(list(latest_results.values()))
    latest_attempt_complete = (
        len(latest_results) == len(manifest["run_profiles"])
        and bool(latest_results)
        and all(result.get("status") == "complete" for result in latest_results.values())
    )
    summary = {
        "summary_version": SUMMARY_VERSION,
        "change_id": manifest["change_id"],
        "manifest_sha256": manifest_sha256,
        "approved_manifest_sha256": approved_manifest_sha256,
        "test_cases_sha256": manifest.get("source", {}).get("test_cases_sha256"),
        "profiles": profiles,
        "steps": steps,
        "progress": progress,
        "final_verdict": final_verdict,
        "final_errors": final_errors,
        "blockers": sorted(set(blockers + final_errors)),
        "latest_run_id": (latest_result or {}).get("run_id"),
        "latest_result_sha256": _result_sha256(latest_result) if latest_result else None,
        "final_run_id": (latest_final or {}).get("run_id"),
        "final_result_sha256": _result_sha256(latest_final) if latest_final else None,
        "latest_attempt_complete": latest_attempt_complete,
        "missing_profiles": sorted(missing_profiles),
        "unknown_profiles": sorted(unknown_profiles),
    }
    return summary


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Reduce test run results into evidence-summary.json")
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--approved-manifest-sha256", required=True)
    parser.add_argument("--evidence-dir", required=True)
    parser.add_argument("--repo-root", default=".")
    parser.add_argument("--out")
    args = parser.parse_args(argv)
    try:
        repo_root = Path(args.repo_root).resolve()
        evidence_dir = Path(args.evidence_dir).resolve()
        manifest_path = Path(args.manifest).resolve()
        manifest = load_manifest(manifest_path)
        test_cases_path = resolve_test_cases_path(manifest, repo_root)
        validate_manifest(manifest, repo_root, test_cases_path=test_cases_path)
        digest = canonical_manifest_hash(manifest)
        summary = reduce_evidence(manifest, digest, args.approved_manifest_sha256, evidence_dir, repo_root)
        out_path = Path(args.out).resolve() if args.out else evidence_dir / "evidence-summary.json"
        atomic_write_json(out_path, summary)
        dump_stdout(
            {
                "status": "success",
                "summary_path": str(out_path),
                "summary_sha256": sha256_file(out_path),
                "final_verdict": summary["final_verdict"],
                "blockers": summary["blockers"],
            }
        )
        return 0
    except (ReducerError, ManifestError, ValueError, OSError) as exc:
        dump_stdout({"status": "error", "error": str(exc)})
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
