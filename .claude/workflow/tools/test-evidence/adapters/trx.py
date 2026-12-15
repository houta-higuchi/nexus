"""Visual Studio TRX adapter (``dotnet test --logger trx``).

The adapter maps TRX ``UnitTestResult`` elements to manifest cases using the
selectors declared in the manifest.  Selector candidates are tried in order:
``testName``, ``className::methodName``, ``className.methodName``,
``className#methodName`` and the bare method name (parameterized rows such as
``Ns.Class.Method(value: 1)`` fall back to the method name when no definition
matches).  Unknown selectors are reported as adapter issues, matching the
JUnit adapter's strict behavior.

When ``required_ids`` is supplied (the runner always supplies the profile's
ids), only results whose case belongs to that set are reported; this keeps a
whole test project run from leaking cases owned by other profiles.  Results
matching a manifest case outside ``required_ids`` are ignored silently.

If the TRX artifact does not exist and the command exited non-zero, the run is
treated as a build/execution failure: every required case of the profile is
reported as ``failed`` with an explanatory ``note``.  TDD red phases in
compiled languages commonly fail at compile time, before any TRX can be
written; synthesizing failures lets the reducer record ``RED_OK`` for an
expected failure while green/final runs still fail instead of passing.
"""

from __future__ import annotations

import hashlib
import xml.etree.ElementTree as ET
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence, Tuple


class AdapterError(Exception):
    pass


def _local_name(tag: Any) -> str:
    if not isinstance(tag, str):
        return ""
    return tag.rsplit("}", 1)[-1]


def _outcome_status(outcome: Optional[str]) -> str:
    value = (outcome or "").strip().lower()
    if value == "passed":
        return "passed"
    if value in {"notexecuted", "inconclusive", "pending"}:
        return "skipped"
    return "failed"


def _duration_ms(raw: Optional[str]) -> int:
    if not raw:
        return 0
    text = raw.strip()
    try:
        hours, minutes, seconds = text.split(":")
        total = int(hours) * 3600 + int(minutes) * 60 + float(seconds)
        return int(round(total * 1000))
    except (TypeError, ValueError):
        try:
            return int(round(float(text) * 1000))
        except (TypeError, ValueError):
            return 0


def _test_definitions(root: ET.Element) -> Dict[str, Tuple[str, str]]:
    definitions: Dict[str, Tuple[str, str]] = {}
    for element in root.iter():
        if _local_name(element.tag) != "UnitTest":
            continue
        test_id = element.get("id") or ""
        if not test_id:
            continue
        class_name = ""
        method_name = ""
        for child in element:
            if _local_name(child.tag) == "TestMethod":
                class_name = child.get("className") or ""
                method_name = child.get("name") or ""
                break
        definitions[test_id] = (class_name, method_name)
    return definitions


def _selector_candidates(test_name: str, class_name: str, method_name: str) -> List[str]:
    candidates: List[str] = []
    if test_name:
        candidates.append(test_name)
    if class_name and method_name:
        candidates.append("%s::%s" % (class_name, method_name))
        candidates.append("%s.%s" % (class_name, method_name))
        candidates.append("%s#%s" % (class_name, method_name))
    if method_name:
        candidates.append(method_name)
    elif test_name:
        candidates.append(test_name.split("(", 1)[0].rsplit(".", 1)[-1])
    return list(dict.fromkeys(candidate for candidate in candidates if candidate))


def _selector_map(cases: Sequence[Dict[str, Any]]) -> Dict[str, str]:
    mapping: Dict[str, str] = {}
    for case in cases:
        case_id = case.get("case_id")
        selectors = case.get("selectors") or []
        if not isinstance(case_id, str) or not isinstance(selectors, list):
            continue
        for selector in selectors:
            if isinstance(selector, str) and selector:
                mapping.setdefault(selector, case_id)
    return mapping


def _failure_text(element: ET.Element) -> str:
    parts: List[str] = []
    for child in element.iter():
        if _local_name(child.tag) in {"Message", "StackTrace"} and child.text:
            text = child.text.strip()
            if text:
                parts.append(text)
    return "\n".join(parts)


def _synthesized_failure(
    cases: Sequence[Dict[str, Any]],
    required_ids: Sequence[str],
    exit_code: int,
) -> Dict[str, Any]:
    required = list(dict.fromkeys(required_ids))
    required_set = set(required)
    digest_source = "TRX artifact was not produced; dotnet test exited with code %s" % exit_code
    digest = hashlib.sha256(digest_source.encode("utf-8")).hexdigest()
    note = "TRX artifact was not produced; command exited with code %s; failures synthesized for required cases" % exit_code
    results: List[Dict[str, Any]] = []
    seen = set()
    for case in cases:
        case_id = case.get("case_id")
        if not isinstance(case_id, str) or case_id not in required_set or case_id in seen:
            continue
        seen.add(case_id)
        selectors = case.get("selectors") or []
        raw_selector = next(
            (selector for selector in selectors if isinstance(selector, str) and selector),
            case_id,
        )
        results.append(
            {
                "case_id": case_id,
                "raw_selector": raw_selector,
                "status": "failed",
                "duration_ms": 0,
                "retries": 0,
                "failure_digest": digest,
                "note": note,
            }
        )
    for case_id in required:
        if case_id in seen:
            continue
        seen.add(case_id)
        results.append(
            {
                "case_id": case_id,
                "raw_selector": case_id,
                "status": "failed",
                "duration_ms": 0,
                "retries": 0,
                "failure_digest": digest,
                "note": note,
            }
        )
    return {"cases": results, "checks": [], "issues": []}


def parse(
    artifact_path: Path,
    cases: Sequence[Dict[str, Any]],
    required_ids: Optional[Sequence[str]] = None,
    exit_code: Optional[int] = None,
) -> Dict[str, Any]:
    if not artifact_path.is_file():
        if required_ids and exit_code is not None and exit_code != 0:
            return _synthesized_failure(cases, required_ids, exit_code)
        raise AdapterError("TRX artifact does not exist: %s" % artifact_path)
    try:
        root = ET.parse(str(artifact_path)).getroot()
    except ET.ParseError as exc:
        raise AdapterError("invalid TRX XML: %s" % exc)
    if _local_name(root.tag) != "TestRun":
        raise AdapterError("invalid TRX XML: root element is not TestRun")

    definitions = _test_definitions(root)
    mapping = _selector_map(cases)
    required = set(required_ids) if required_ids is not None else None
    grouped: Dict[str, List[Dict[str, Any]]] = {}
    issues: List[Dict[str, Any]] = []

    for element in root.iter():
        if _local_name(element.tag) != "UnitTestResult":
            continue
        test_name = element.get("testName") or ""
        class_name, method_name = definitions.get(element.get("testId") or "", ("", ""))
        if not class_name and not method_name and test_name:
            method_name = test_name.split("(", 1)[0].rsplit(".", 1)[-1]
        candidates = _selector_candidates(test_name, class_name, method_name)
        matched_case: Optional[str] = None
        matched_selector: Optional[str] = None
        for candidate in candidates:
            if candidate in mapping:
                matched_case = mapping[candidate]
                matched_selector = candidate
                break
        if matched_case is None:
            issues.append(
                {
                    "kind": "unknown_selector",
                    "raw_selector": candidates[0] if candidates else "",
                    "test_name": test_name,
                }
            )
            continue
        if required is not None and matched_case not in required:
            continue

        status = _outcome_status(element.get("outcome"))
        failure = _failure_text(element)
        grouped.setdefault(matched_case, []).append(
            {
                "status": status,
                "selector": matched_selector or (candidates[0] if candidates else ""),
                "duration_ms": _duration_ms(element.get("duration")),
                "failure_digest": hashlib.sha256(failure.encode("utf-8")).hexdigest() if failure else None,
            }
        )

    results: List[Dict[str, Any]] = []
    priority = {"passed": 0, "skipped": 1, "failed": 2}
    for case in cases:
        case_id = case.get("case_id")
        entries = grouped.get(case_id, [])
        if not entries:
            continue
        status = max((entry["status"] for entry in entries), key=lambda item: priority.get(item, 0))
        results.append(
            {
                "case_id": case_id,
                "raw_selector": entries[0]["selector"],
                "status": status,
                "duration_ms": sum(entry["duration_ms"] for entry in entries),
                "retries": max(0, len(entries) - 1),
                "failure_digest": next(
                    (entry["failure_digest"] for entry in entries if entry["failure_digest"]),
                    None,
                ),
            }
        )

    return {"cases": results, "checks": [], "issues": issues}
