"""Shared helpers for the local test evidence pipeline.

Only Python 3 standard library is used.  These helpers deliberately avoid
language- or framework-specific behaviour so the runner can execute any
command approved by a test manifest.
"""

from __future__ import annotations

import glob
import hashlib
import json
import os
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, Iterable, List, Optional, Tuple


RUNNER_VERSION = "1"
RESULT_VERSION = 1
SUMMARY_VERSION = 1

# Build artifact / dependency directories never contribute to test file
# fingerprints: compiled outputs under a test root (e.g. .NET obj/**/*.cs or
# bin/**) are generated while a profile runs and are not test sources.
IGNORED_HASH_DIR_NAMES = frozenset({"bin", "obj", "node_modules", "dist", "__pycache__"})


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="microseconds").replace("+00:00", "Z")


def parse_time(value: str) -> datetime:
    if not isinstance(value, str):
        raise ValueError("timestamp must be a string")
    text = value.replace("Z", "+00:00")
    return datetime.fromisoformat(text)


def canonical_json_bytes(value: Any) -> bytes:
    return json.dumps(
        value,
        ensure_ascii=False,
        sort_keys=True,
        separators=(",", ":"),
    ).encode("utf-8")


def sha256_bytes(value: bytes) -> str:
    return hashlib.sha256(value).hexdigest()


def sha256_text(value: str) -> str:
    return sha256_bytes(value.encode("utf-8"))


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def load_json(path: Path) -> Any:
    with path.open("r", encoding="utf-8") as handle:
        return json.load(handle)


def atomic_write_json(path: Path, value: Any) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temp_name = tempfile.mkstemp(prefix=".tmp-", suffix=".json", dir=str(path.parent))
    temp_path = Path(temp_name)
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as handle:
            json.dump(value, handle, ensure_ascii=False, indent=2, sort_keys=True)
            handle.write("\n")
        os.replace(temp_path, path)
    finally:
        if temp_path.exists():
            temp_path.unlink()


def atomic_write_text(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temp_name = tempfile.mkstemp(prefix=".tmp-", suffix=".txt", dir=str(path.parent))
    temp_path = Path(temp_name)
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as handle:
            handle.write(text)
        os.replace(temp_path, path)
    finally:
        if temp_path.exists():
            temp_path.unlink()


def safe_relative_path(value: str) -> str:
    if not isinstance(value, str) or not value:
        raise ValueError("path must be a non-empty string")
    if os.path.isabs(value):
        raise ValueError("path must be relative: %s" % value)
    normal = os.path.normpath(value)
    if normal == ".." or normal.startswith("../") or normal.startswith("..\\"):
        raise ValueError("path escapes its base: %s" % value)
    return normal.replace(os.sep, "/")


def safe_join(root: Path, relative: str) -> Path:
    root = root.resolve()
    candidate = (root / safe_relative_path(relative)).resolve()
    if candidate != root and root not in candidate.parents:
        raise ValueError("path escapes repository: %s" % relative)
    return candidate


def _is_ignored_hash_path(relative: str) -> bool:
    """Return True when any directory segment is hidden or a build/dependency dir."""

    parts = relative.split("/")
    for part in parts[:-1]:
        if part.startswith(".") or part in IGNORED_HASH_DIR_NAMES:
            return True
    return False


def collect_file_hashes(root: Path, patterns: Iterable[str]) -> Dict[str, str]:
    """Hash files matched by repo-relative glob patterns.

    Files under hidden directories or build artifact / dependency directories
    (``bin``, ``obj``, ``node_modules``, ``dist``, ``__pycache__``) are skipped
    so generated outputs never enter test file fingerprints.  Missing files are
    omitted; schema/lint/reducer validation decides whether that is acceptable
    for the profile.
    """

    hashes: Dict[str, str] = {}
    for pattern in patterns:
        if not isinstance(pattern, str) or not pattern:
            continue
        absolute_pattern = str(root / pattern)
        for matched in glob.glob(absolute_pattern, recursive=True):
            path = Path(matched)
            if not path.is_file():
                continue
            try:
                relative = path.resolve().relative_to(root.resolve()).as_posix()
            except ValueError:
                continue
            if _is_ignored_hash_path(relative):
                continue
            hashes[relative] = sha256_file(path)
    return {key: hashes[key] for key in sorted(hashes)}


def read_text(path: Path) -> str:
    return path.read_text(encoding="utf-8", errors="replace")


def dump_stdout(value: Any) -> None:
    print(json.dumps(value, ensure_ascii=False, indent=2, sort_keys=True))


def ensure_list(value: Any, name: str) -> List[Any]:
    if not isinstance(value, list):
        raise ValueError("%s must be a list" % name)
    return value


def ensure_dict(value: Any, name: str) -> Dict[str, Any]:
    if not isinstance(value, dict):
        raise ValueError("%s must be an object" % name)
    return value


def latest_by_started_at(results: Iterable[Dict[str, Any]]) -> Optional[Dict[str, Any]]:
    latest: Optional[Dict[str, Any]] = None
    latest_key: Optional[Tuple[str, str]] = None
    for item in results:
        started = item.get("started_at")
        run_id = item.get("run_id")
        if not isinstance(started, str) or not isinstance(run_id, str):
            continue
        key = (started, run_id)
        if latest_key is None or key > latest_key:
            latest = item
            latest_key = key
    return latest
