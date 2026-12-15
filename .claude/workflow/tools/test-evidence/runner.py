"""Execute one approved test profile and write an immutable result snapshot.

The runner is intentionally language-agnostic: it executes an argv array in a
working directory and delegates report parsing to a registered adapter.  It
never uses a shell and never executes commands not present in the manifest.
"""

from __future__ import annotations

import argparse
import os
import subprocess
import sys
import uuid
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent))

from adapters import exit_code as exit_code_adapter  # noqa: E402
from adapters import junit_xml as junit_adapter  # noqa: E402
from adapters import trx as trx_adapter  # noqa: E402
from common import (  # noqa: E402
    RUNNER_VERSION,
    RESULT_VERSION,
    atomic_write_json,
    collect_file_hashes,
    dump_stdout,
    safe_join,
    sha256_file,
    utc_now,
)
from manifest import (  # noqa: E402
    ManifestError,
    canonical_manifest_hash as manifest_hash,
    load_manifest,
    resolve_test_cases_path,
    validate_manifest,
)


class RunnerError(Exception):
    pass


def _runner_hash() -> str:
    return sha256_file(Path(__file__).resolve())


def _write_log(path: Path, value: Optional[str]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(value or "", encoding="utf-8", errors="replace")


def _artifact_hashes(evidence_dir: Path, relative_paths: Sequence[str]) -> List[Dict[str, str]]:
    seen = set()
    artifacts: List[Dict[str, str]] = []
    for relative in relative_paths:
        if not relative:
            continue
        if relative.endswith(".result.json") or relative == ".runner.lock":
            continue
        try:
            path = safe_join(evidence_dir, relative)
        except ValueError:
            continue
        if not path.is_file() or relative in seen:
            continue
        seen.add(relative)
        artifacts.append({"path": relative, "sha256": sha256_file(path)})
    return sorted(artifacts, key=lambda item: item["path"])


def _profile_map(manifest: Dict[str, Any]) -> Dict[str, Dict[str, Any]]:
    return {profile["profile_id"]: profile for profile in manifest["run_profiles"]}


def _initial_result(
    run_id: str,
    manifest: Dict[str, Any],
    manifest_sha256: str,
    approved_manifest_sha256: str,
    profile: Dict[str, Any],
    argv: Sequence[str],
) -> Dict[str, Any]:
    return {
        "result_version": RESULT_VERSION,
        "run_id": run_id,
        "change_id": manifest["change_id"],
        "profile_id": profile["profile_id"],
        "phase": profile["phase"],
        "step_id": profile["step_id"],
        "status": "running",
        "started_at": utc_now(),
        "manifest_sha256": manifest_sha256,
        "approved_manifest_sha256": approved_manifest_sha256,
        "argv": list(argv),
        "cwd": profile["cwd"],
        "exit_code": None,
        "timed_out": False,
        "adapter": profile["adapter"],
        "adapter_status": None,
        "cases": [],
        "checks": [],
        "adapter_issues": [],
        "test_file_hashes_before": {},
        "test_file_hashes": {},
        "test_files_changed": False,
        "artifacts": [],
        "runner": {"version": RUNNER_VERSION, "sha256": _runner_hash()},
    }


def _run_command(argv: Sequence[str], cwd: Path, timeout: int) -> Dict[str, Any]:
    try:
        completed = subprocess.run(
            list(argv),
            cwd=str(cwd),
            capture_output=True,
            text=True,
            timeout=timeout,
            shell=False,
            check=False,
        )
        return {
            "status": "complete",
            "exit_code": completed.returncode,
            "stdout": completed.stdout,
            "stderr": completed.stderr,
            "timed_out": False,
            "error": None,
        }
    except subprocess.TimeoutExpired as exc:
        return {
            "status": "aborted",
            "exit_code": None,
            "stdout": exc.stdout if isinstance(exc.stdout, str) else None,
            "stderr": exc.stderr if isinstance(exc.stderr, str) else None,
            "timed_out": True,
            "error": "command timed out after %s seconds" % timeout,
        }
    except OSError as exc:
        return {
            "status": "runner_error",
            "exit_code": None,
            "stdout": None,
            "stderr": str(exc),
            "timed_out": False,
            "error": str(exc),
        }


def _adapter_result(
    profile: Dict[str, Any],
    manifest: Dict[str, Any],
    primary_path: Path,
    primary_relative: str,
    exit_code: Optional[int],
) -> Dict[str, Any]:
    adapter_id = profile["adapter"]
    required_ids = profile["required_ids"]
    if adapter_id == "junit-xml":
        return junit_adapter.parse(primary_path, manifest["cases"])
    if adapter_id == "trx":
        return trx_adapter.parse(
            primary_path,
            manifest["cases"],
            required_ids=required_ids,
            exit_code=exit_code,
        )
    if adapter_id == "exit-code":
        return exit_code_adapter.build(exit_code if exit_code is not None else 1, required_ids, primary_relative)
    raise RunnerError("unsupported adapter: %s" % adapter_id)


def run_profile(
    manifest_path: Path,
    approved_manifest_sha256: str,
    profile_id: str,
    evidence_dir: Path,
    repo_root: Path,
    phase: Optional[str] = None,
    change_id: Optional[str] = None,
) -> Dict[str, Any]:
    manifest_path = manifest_path.resolve()
    evidence_dir = evidence_dir.resolve()
    repo_root = repo_root.resolve()
    manifest = load_manifest(manifest_path)
    test_cases_path = resolve_test_cases_path(manifest, repo_root)
    validate_manifest(manifest, repo_root, test_cases_path=test_cases_path)
    manifest_sha256 = manifest_hash(manifest)
    if manifest_sha256 != approved_manifest_sha256:
        raise RunnerError("manifest hash does not match the approved hash")
    if change_id is not None and manifest["change_id"] != change_id:
        raise RunnerError("manifest change_id does not match --change-id")

    profiles = _profile_map(manifest)
    if profile_id not in profiles:
        raise RunnerError("unknown profile_id: %s" % profile_id)
    profile = profiles[profile_id]
    if phase is not None and profile["phase"] != phase:
        raise RunnerError("profile %s is phase %s, not requested phase %s" % (profile_id, profile["phase"], phase))

    evidence_dir.mkdir(parents=True, exist_ok=True)
    lock_path = evidence_dir / ".runner.lock"
    try:
        lock_fd = os.open(str(lock_path), os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    except FileExistsError as exc:
        raise RunnerError("another runner is active for this evidence directory: %s" % lock_path) from exc
    try:
        with os.fdopen(lock_fd, "w", encoding="utf-8") as handle:
            handle.write(str(os.getpid()))

        run_id = uuid.uuid4().hex
        result_path = evidence_dir / ("%s.result.json" % run_id)
        argv = [arg.replace("{{evidence_dir}}", str(evidence_dir)) for arg in profile["argv"]]
        primary_relative = profile["artifact"]
        primary_path = safe_join(evidence_dir, primary_relative)
        primary_path.parent.mkdir(parents=True, exist_ok=True)
        cwd_path = safe_join(repo_root, profile["cwd"])

        result = _initial_result(
            run_id,
            manifest,
            manifest_sha256,
            approved_manifest_sha256,
            profile,
            argv,
        )
        atomic_write_json(result_path, result)

        before = collect_file_hashes(repo_root, manifest["fingerprints"]["include"])
        result["test_file_hashes_before"] = before

        outcome = _run_command(argv, cwd_path, int(profile.get("timeout_seconds", 600)))
        result["status"] = outcome["status"]
        result["exit_code"] = outcome["exit_code"]
        result["timed_out"] = outcome["timed_out"]
        result["finished_at"] = utc_now()
        if outcome["error"]:
            result["error"] = outcome["error"]

        stdout_path = primary_path.with_name(primary_path.name + ".stdout.log")
        stderr_path = primary_path.with_name(primary_path.name + ".stderr.log")
        _write_log(stdout_path, outcome["stdout"])
        _write_log(stderr_path, outcome["stderr"])

        if not primary_path.exists() and profile["adapter"] == "exit-code":
            _write_log(primary_path, (outcome["stdout"] or "") + (outcome["stderr"] or ""))

        if outcome["status"] == "complete":
            try:
                adapter_result = _adapter_result(
                    profile,
                    manifest,
                    primary_path,
                    primary_relative,
                    outcome["exit_code"],
                )
                result["cases"] = adapter_result.get("cases", [])
                result["checks"] = adapter_result.get("checks", [])
                result["adapter_issues"] = adapter_result.get("issues", [])
                for item in result["cases"]:
                    item.setdefault("artifact", primary_relative)
                    item.setdefault("retries", 0)
                for item in result["checks"]:
                    item.setdefault("artifact", primary_relative)
                    item.setdefault("retries", 0)
                if profile["adapter"] == "trx" and not primary_path.exists():
                    _write_log(
                        primary_path,
                        "TRX artifact was not produced (exit code %s); failures synthesized for required cases.\n%s%s"
                        % (
                            outcome["exit_code"],
                            outcome["stdout"] or "",
                            outcome["stderr"] or "",
                        ),
                    )
                result["adapter_status"] = "complete"
            except (
                RunnerError,
                junit_adapter.AdapterError,
                trx_adapter.AdapterError,
                exit_code_adapter.AdapterError,
                OSError,
            ) as exc:
                result["adapter_status"] = "error"
                result["adapter_issues"].append({"kind": "adapter_error", "message": str(exc)})
        else:
            result["adapter_status"] = "error"

        after = collect_file_hashes(repo_root, manifest["fingerprints"]["include"])
        result["test_file_hashes"] = after
        result["test_files_changed"] = before != after

        artifact_paths = [primary_relative, stdout_path.relative_to(evidence_dir).as_posix(), stderr_path.relative_to(evidence_dir).as_posix()]
        for pattern in profile.get("artifact_patterns", []):
            for matched in sorted(evidence_dir.glob(pattern)):
                if matched.is_file():
                    relative = matched.relative_to(evidence_dir).as_posix()
                    if relative.endswith(".result.json") or relative == ".runner.lock":
                        continue
                    artifact_paths.append(relative)
        result["artifacts"] = _artifact_hashes(evidence_dir, artifact_paths)
        atomic_write_json(result_path, result)
        return result
    finally:
        try:
            lock_path.unlink()
        except FileNotFoundError:
            pass


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Run an approved test profile and write a result snapshot")
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--approved-manifest-sha256", required=True)
    parser.add_argument("--profile", required=True)
    parser.add_argument("--phase", choices=["red", "green", "final"])
    parser.add_argument("--change-id")
    parser.add_argument("--evidence-dir", required=True)
    parser.add_argument("--repo-root", default=".")
    args = parser.parse_args(argv)
    try:
        result = run_profile(
            Path(args.manifest).resolve(),
            args.approved_manifest_sha256,
            args.profile,
            Path(args.evidence_dir).resolve(),
            Path(args.repo_root).resolve(),
            phase=args.phase,
            change_id=args.change_id,
        )
        dump_stdout(
            {
                "status": "success",
                "run_id": result["run_id"],
                "profile_id": result["profile_id"],
                "result_status": result["status"],
                "adapter_status": result["adapter_status"],
                "result_path": str(Path(args.evidence_dir).resolve() / ("%s.result.json" % result["run_id"])),
            }
        )
        return 0
    except (RunnerError, ManifestError, ValueError, OSError) as exc:
        dump_stdout({"status": "error", "error": str(exc)})
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
