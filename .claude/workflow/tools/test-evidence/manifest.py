"""Manifest loading, validation, freezing, and canonical hashing."""

from __future__ import annotations

import argparse
import fnmatch
import re
import sys
from pathlib import Path
from typing import Any, Dict, Iterable, List, Optional, Sequence, Set

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import (  # noqa: E402
    atomic_write_json,
    canonical_json_bytes,
    dump_stdout,
    ensure_dict,
    ensure_list,
    load_json,
    safe_join,
    safe_relative_path,
    sha256_bytes,
    sha256_file,
)


ADAPTER_REGISTRY = Path(__file__).resolve().parent / "adapters" / "registry.json"
EXPECTED_VALUES = {"fail", "pass", "not_applicable"}
CASE_KINDS = ("unit", "integration")
CHECK_KINDS = ("integration", "static_analysis", "build_verification")
CASE_EXPECTED_RED = {"fail", "pass"}
CHECK_EXPECTED_RED = {"fail", "pass", "not_applicable"}
PHASES = {"red", "green", "final"}
HEX64 = re.compile(r"^[a-fA-F0-9]{64}$")


class ManifestError(Exception):
    pass


def load_manifest(path: Path) -> Dict[str, Any]:
    try:
        value = load_json(path)
    except FileNotFoundError as exc:
        raise ManifestError("manifest not found: %s" % path) from exc
    except ValueError as exc:
        raise ManifestError("invalid JSON in manifest %s: %s" % (path, exc)) from exc
    if not isinstance(value, dict):
        raise ManifestError("manifest must be a JSON object")
    return value


def load_registry(path: Optional[Path] = None) -> Dict[str, Dict[str, Any]]:
    registry_path = path or ADAPTER_REGISTRY
    try:
        raw = load_json(registry_path)
    except (FileNotFoundError, ValueError) as exc:
        raise ManifestError("adapter registry is missing or invalid: %s" % exc) from exc
    adapters = raw.get("adapters") if isinstance(raw, dict) else None
    if not isinstance(adapters, list):
        raise ManifestError("adapter registry must contain adapters[]")
    result: Dict[str, Dict[str, Any]] = {}
    for item in adapters:
        if not isinstance(item, dict):
            raise ManifestError("adapter registry entries must be objects")
        adapter_id = item.get("adapter_id")
        if not isinstance(adapter_id, str) or not adapter_id:
            raise ManifestError("adapter registry entry missing adapter_id")
        if adapter_id in result:
            raise ManifestError("duplicate adapter_id in registry: %s" % adapter_id)
        result[adapter_id] = item
    return result


def manifest_contract(manifest: Dict[str, Any]) -> Dict[str, Any]:
    """Return the approved contract body.

    Approval metadata must not change the contract hash.  Current manifests
    have no approval metadata, but excluding these keys keeps the rule stable
    if a future workflow adds it.
    """

    excluded = {"approval", "approved_manifest_sha256", "manifest_sha256"}
    return {key: value for key, value in manifest.items() if key not in excluded}


def canonical_manifest_hash(manifest: Dict[str, Any]) -> str:
    return sha256_bytes(canonical_json_bytes(manifest_contract(manifest)))


def _require(condition: bool, message: str) -> None:
    if not condition:
        raise ManifestError(message)


def _safe_join(root: Path, relative: str) -> Path:
    try:
        return safe_join(root, relative)
    except ValueError as exc:
        raise ManifestError(str(exc)) from exc


def _safe_relative(value: str) -> str:
    try:
        return safe_relative_path(value)
    except ValueError as exc:
        raise ManifestError(str(exc)) from exc


def _reject_unknown(value: Dict[str, Any], allowed: Iterable[str], location: str) -> None:
    unknown = sorted(set(value) - set(allowed))
    _require(not unknown, "%s has unknown fields: %s" % (location, ", ".join(unknown)))


def _glob_match(relative: str, pattern: str) -> bool:
    path_parts = [part for part in relative.split("/") if part]
    pattern_parts = [part for part in pattern.split("/") if part]

    def match(pattern_index: int, path_index: int) -> bool:
        if pattern_index == len(pattern_parts):
            return path_index == len(path_parts)
        part = pattern_parts[pattern_index]
        if part == "**":
            if match(pattern_index + 1, path_index):
                return True
            return path_index < len(path_parts) and match(pattern_index, path_index + 1)
        if path_index == len(path_parts):
            return False
        return fnmatch.fnmatchcase(path_parts[path_index], part) and match(
            pattern_index + 1, path_index + 1
        )

    return match(0, 0)


def _fingerprint_covered(repo_root: Path, patterns: Sequence[str], test_file: str) -> bool:
    _safe_join(repo_root, test_file)
    relative = _safe_relative(test_file)
    for pattern in patterns:
        if _glob_match(relative, _safe_relative(pattern)):
            return True
    return False


def _validate_expected(value: Any, location: str, allowed_red: Set[str]) -> None:
    expected = ensure_dict(value, "%s.expected" % location)
    _reject_unknown(expected, {"red", "green", "final"}, "%s.expected" % location)
    _require(set(expected) == {"red", "green", "final"}, "%s.expected must contain red/green/final" % location)
    for phase, result in expected.items():
        _require(result in EXPECTED_VALUES, "%s.expected.%s has invalid value %r" % (location, phase, result))
    _require(
        expected["red"] in allowed_red,
        "%s.expected.red has invalid value %r for this item kind (allowed: %s)"
        % (location, expected["red"], ", ".join(sorted(allowed_red))),
    )
    _require(expected["green"] == "pass", "%s.expected.green must be pass" % location)
    _require(expected["final"] == "pass", "%s.expected.final must be pass" % location)


def _validate_selector(selector: Any, location: str) -> str:
    _require(isinstance(selector, str) and bool(selector.strip()), "%s must be a non-empty string" % location)
    return selector


def _validate_item(item: Any, kind: str, registry: Dict[str, Dict[str, Any]], repo_root: Path) -> Dict[str, Any]:
    _require(isinstance(item, dict), "%s must be an object" % kind)
    item_id_key = "case_id" if kind == "case" else "check_id"
    allowed = {
        "case_id", "check_id", "title", "kind", "required", "owner_step",
        "covers", "test_file", "selectors", "expected",
    }
    _reject_unknown(item, allowed, kind)
    item_id = item.get(item_id_key)
    _require(isinstance(item_id, str) and bool(item_id), "%s missing %s" % (kind, item_id_key))
    item_kind = item.get("kind")
    allowed_kinds = CASE_KINDS if kind == "case" else CHECK_KINDS
    _require(
        isinstance(item_kind, str) and item_kind in allowed_kinds,
        "%s %s has invalid kind %r; allowed kinds: %s" % (kind, item_id, item_kind, ", ".join(allowed_kinds)),
    )
    _require(isinstance(item.get("required"), bool), "%s %s required must be boolean" % (kind, item_id))
    owner_step = item.get("owner_step")
    _require(isinstance(owner_step, str) and bool(owner_step), "%s %s missing owner_step" % (kind, item_id))
    covers = item.get("covers")
    _require(isinstance(covers, list) and bool(covers), "%s %s covers must be a non-empty list" % (kind, item_id))
    for index, cover in enumerate(covers):
        _require(isinstance(cover, str) and bool(cover), "%s %s covers[%d] must be a string" % (kind, item_id, index))
    allowed_red = CASE_EXPECTED_RED if kind == "case" else CHECK_EXPECTED_RED
    _validate_expected(item.get("expected"), "%s %s" % (kind, item_id), allowed_red)
    if kind == "case":
        test_file = item.get("test_file")
        _require(isinstance(test_file, str) and bool(test_file), "case %s missing test_file" % item_id)
        _safe_join(repo_root, test_file)
        selectors = item.get("selectors")
        _require(isinstance(selectors, list) and bool(selectors), "case %s selectors must be a non-empty list" % item_id)
        for index, selector in enumerate(selectors):
            _validate_selector(selector, "case %s selectors[%d]" % (item_id, index))
    return item


def _validate_profile(profile: Any, registry: Dict[str, Dict[str, Any]], cases: Dict[str, Any], checks: Dict[str, Any], repo_root: Path) -> Dict[str, Any]:
    _require(isinstance(profile, dict), "run profile must be an object")
    _reject_unknown(
        profile,
        {
            "profile_id", "phase", "step_id", "adapter", "argv", "cwd",
            "required_ids", "artifact", "artifact_patterns", "preconditions",
            "timeout_seconds",
        },
        "run profile",
    )
    profile_id = profile.get("profile_id")
    _require(isinstance(profile_id, str) and bool(profile_id), "run profile missing profile_id")
    phase = profile.get("phase")
    _require(phase in PHASES, "profile %s has invalid phase %r" % (profile_id, phase))
    step_id = profile.get("step_id")
    _require(isinstance(step_id, str) and bool(step_id), "profile %s missing step_id" % profile_id)
    adapter_id = profile.get("adapter")
    _require(isinstance(adapter_id, str) and adapter_id in registry, "profile %s uses unregistered adapter %r" % (profile_id, adapter_id))
    argv = profile.get("argv")
    _require(isinstance(argv, list) and bool(argv), "profile %s argv must be a non-empty list" % profile_id)
    for index, arg in enumerate(argv):
        _require(isinstance(arg, str), "profile %s argv[%d] must be a string" % (profile_id, index))
    cwd = profile.get("cwd")
    _require(isinstance(cwd, str) and bool(cwd), "profile %s missing cwd" % profile_id)
    cwd_path = _safe_join(repo_root, cwd)
    _require(cwd_path.is_dir(), "profile %s cwd does not exist: %s" % (profile_id, cwd))
    required_ids = profile.get("required_ids")
    _require(isinstance(required_ids, list) and bool(required_ids), "profile %s required_ids must be a non-empty list" % profile_id)
    _require(len(set(required_ids)) == len(required_ids), "profile %s has duplicate required_ids" % profile_id)
    all_items = dict(cases)
    all_items.update(checks)
    referenced_kinds: Set[str] = set()
    for required_id in required_ids:
        _require(isinstance(required_id, str) and required_id in all_items, "profile %s references unknown required id %r" % (profile_id, required_id))
        referenced_kinds.add(all_items[required_id]["kind"])
    _require(
        len(referenced_kinds) <= 1,
        "profile %s must not mix required item kinds: %s" % (profile_id, ", ".join(sorted(referenced_kinds))),
    )
    produces = registry[adapter_id].get("produces") or []
    if adapter_id == "junit-xml":
        _require(all(required_id in cases for required_id in required_ids), "junit-xml profile %s must require cases only" % profile_id)
    if adapter_id == "trx":
        _require(all(required_id in cases for required_id in required_ids), "trx profile %s must require cases only" % profile_id)
    if adapter_id == "exit-code":
        _require(all(required_id in checks for required_id in required_ids), "exit-code profile %s must require checks only" % profile_id)
        _require(len(required_ids) == 1, "exit-code profile %s must have exactly one check" % profile_id)
    artifact = profile.get("artifact")
    _require(isinstance(artifact, str) and bool(artifact), "profile %s missing artifact" % profile_id)
    _safe_relative(artifact)
    timeout = profile.get("timeout_seconds", 600)
    _require(isinstance(timeout, int) and timeout > 0, "profile %s timeout_seconds must be a positive integer" % profile_id)
    patterns = profile.get("artifact_patterns", [])
    _require(isinstance(patterns, list), "profile %s artifact_patterns must be a list" % profile_id)
    for pattern in patterns:
        _require(isinstance(pattern, str) and bool(pattern), "profile %s artifact_patterns entries must be strings" % profile_id)
        _safe_relative(pattern)
    preconditions = profile.get("preconditions", [])
    _require(isinstance(preconditions, list), "profile %s preconditions must be a list" % profile_id)
    for item in preconditions:
        _require(isinstance(item, str) and bool(item), "profile %s preconditions entries must be strings" % profile_id)
    return profile


def validate_manifest(
    manifest: Dict[str, Any],
    repo_root: Path,
    test_cases_path: Optional[Path] = None,
    require_test_cases_hash: bool = True,
    registry: Optional[Dict[str, Dict[str, Any]]] = None,
) -> None:
    _reject_unknown(
        manifest,
        {
            "manifest_version", "change_id", "mode", "source", "cases", "checks",
            "run_profiles", "fingerprints", "approval", "approved_manifest_sha256",
            "manifest_sha256",
        },
        "manifest",
    )
    _require(manifest.get("manifest_version") == 1, "manifest_version must be 1")
    _require(isinstance(manifest.get("change_id"), str) and bool(manifest.get("change_id")), "missing change_id")
    _require(manifest.get("mode") in {"full", "lightweight"}, "mode must be full or lightweight")
    source = ensure_dict(manifest.get("source"), "source")
    _reject_unknown(source, {"test_cases_path", "test_cases_sha256", "plan_path"}, "source")
    _require(isinstance(source.get("test_cases_path"), str) and bool(source.get("test_cases_path")), "source.test_cases_path is required")
    _safe_join(repo_root, source["test_cases_path"])
    source_hash = source.get("test_cases_sha256")
    if require_test_cases_hash:
        _require(isinstance(source_hash, str) and bool(HEX64.match(source_hash)), "source.test_cases_sha256 must be a 64-char hex hash")
    else:
        _require(source_hash is None or source_hash == "" or (isinstance(source_hash, str) and bool(HEX64.match(source_hash))), "source.test_cases_sha256 must be empty or a 64-char hex hash")

    cases_raw = ensure_list(manifest.get("cases"), "cases")
    checks_raw = ensure_list(manifest.get("checks"), "checks")
    registry_map = registry or load_registry()

    cases: Dict[str, Dict[str, Any]] = {}
    checks: Dict[str, Dict[str, Any]] = {}
    all_ids: Set[str] = set()
    selectors: Dict[str, str] = {}
    for item in cases_raw:
        validated = _validate_item(item, "case", registry_map, repo_root)
        case_id = validated["case_id"]
        _require(case_id not in all_ids, "duplicate case/check id: %s" % case_id)
        all_ids.add(case_id)
        cases[case_id] = validated
        for selector in validated["selectors"]:
            _require(selector not in selectors, "duplicate selector %r in cases %s and %s" % (selector, selectors.get(selector), case_id))
            selectors[selector] = case_id
    for item in checks_raw:
        validated = _validate_item(item, "check", registry_map, repo_root)
        check_id = validated["check_id"]
        _require(check_id not in all_ids, "duplicate case/check id: %s" % check_id)
        all_ids.add(check_id)
        checks[check_id] = validated

    profiles_raw = ensure_list(manifest.get("run_profiles"), "run_profiles")
    _require(bool(profiles_raw), "run_profiles must not be empty")
    profiles: Dict[str, Dict[str, Any]] = {}
    covered_ids: Set[str] = set()
    step_ids: Set[str] = set()
    for profile in profiles_raw:
        validated = _validate_profile(profile, registry_map, cases, checks, repo_root)
        profile_id = validated["profile_id"]
        _require(profile_id not in profiles, "duplicate profile_id: %s" % profile_id)
        profiles[profile_id] = validated
        covered_ids.update(validated["required_ids"])
        step_ids.add(validated["step_id"])

    for item_id, item in list(cases.items()) + list(checks.items()):
        if item.get("required"):
            _require(item_id in covered_ids, "required id %s is not referenced by any run profile" % item_id)
        _require(item["owner_step"] in step_ids, "id %s owner_step %s has no run profile" % (item_id, item["owner_step"]))

    fingerprints = ensure_dict(manifest.get("fingerprints"), "fingerprints")
    _reject_unknown(fingerprints, {"algorithm", "include"}, "fingerprints")
    _require(fingerprints.get("algorithm") == "sha256", "fingerprints.algorithm must be sha256")
    include = fingerprints.get("include")
    _require(isinstance(include, list), "fingerprints.include must be a list")
    for pattern in include:
        _require(isinstance(pattern, str) and bool(pattern), "fingerprints.include entries must be strings")
        _safe_relative(pattern)
    for case_id, case in cases.items():
        _require(
            _fingerprint_covered(repo_root, include, case["test_file"]),
            "fingerprints.include does not cover test_file %s of case %s" % (case["test_file"], case_id),
        )

    if test_cases_path is not None:
        _require(test_cases_path.is_file(), "test cases document not found: %s" % test_cases_path)
        actual = sha256_file(test_cases_path)
        if isinstance(source_hash, str) and source_hash:
            _require(actual == source_hash, "source.test_cases_sha256 does not match %s" % test_cases_path)


def freeze_manifest(manifest: Dict[str, Any], repo_root: Path, test_cases_override: Optional[Path] = None) -> Dict[str, Any]:
    source = ensure_dict(manifest.get("source"), "source")
    if test_cases_override is not None:
        try:
            relative = test_cases_override.resolve().relative_to(repo_root.resolve()).as_posix()
        except ValueError as exc:
            raise ManifestError("test cases document must be inside the repository") from exc
        source["test_cases_path"] = relative
    test_cases_path = _safe_join(repo_root, source["test_cases_path"])
    _require(test_cases_path.is_file(), "test cases document not found: %s" % test_cases_path)
    source["test_cases_sha256"] = sha256_file(test_cases_path)
    validate_manifest(manifest, repo_root, test_cases_path=test_cases_path, require_test_cases_hash=True)
    return manifest


def resolve_test_cases_path(manifest: Dict[str, Any], repo_root: Path) -> Path:
    source = ensure_dict(manifest.get("source"), "source")
    return _safe_join(repo_root, source["test_cases_path"])


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Test manifest freeze/lint/hash tool")
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("freeze", "lint", "hash"):
        command = sub.add_parser(name)
        command.add_argument("--manifest", required=True)
        command.add_argument("--repo-root", default=".")
        if name == "freeze":
            command.add_argument("--test-cases")
        if name == "lint":
            command.add_argument("--allow-unfrozen", action="store_true")
            command.add_argument("--approved-sha256")

    args = parser.parse_args(argv)
    repo_root = Path(args.repo_root).resolve()
    manifest_path = Path(args.manifest).resolve()
    try:
        manifest = load_manifest(manifest_path)
        if args.command == "freeze":
            override = Path(args.test_cases).resolve() if args.test_cases else None
            manifest = freeze_manifest(manifest, repo_root, override)
            atomic_write_json(manifest_path, manifest)
            dump_stdout(
                {
                    "status": "success",
                    "manifest_path": str(manifest_path),
                    "manifest_sha256": canonical_manifest_hash(manifest),
                    "test_cases_sha256": manifest["source"]["test_cases_sha256"],
                }
            )
            return 0
        test_cases_path = resolve_test_cases_path(manifest, repo_root)
        validate_manifest(
            manifest,
            repo_root,
            test_cases_path=test_cases_path,
            require_test_cases_hash=not getattr(args, "allow_unfrozen", False),
        )
        digest = canonical_manifest_hash(manifest)
        if getattr(args, "approved_sha256", None):
            _require(digest == args.approved_sha256, "manifest hash does not match approved hash")
        if args.command == "hash":
            dump_stdout({"manifest_sha256": digest})
        else:
            dump_stdout({"status": "success", "manifest_sha256": digest})
        return 0
    except (ManifestError, ValueError, OSError) as exc:
        dump_stdout({"status": "error", "error": str(exc)})
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
