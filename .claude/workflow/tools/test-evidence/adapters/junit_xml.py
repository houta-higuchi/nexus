"""JUnit XML adapter.

The adapter is deliberately framework-neutral: it maps JUnit ``testcase``
elements to manifest cases using the selectors declared in the manifest.  A
selector may be expressed as:

* ``file::test name``
* ``classname::test name``
* ``classname.test name``
* ``test name``

Unknown selectors are reported as adapter issues; the reducer treats those
issues as invalid evidence rather than silently ignoring extra tests.
"""

from __future__ import annotations

import hashlib
import xml.etree.ElementTree as ET
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence, Tuple


class AdapterError(Exception):
    pass


def _failure_text(element: ET.Element) -> str:
    for child in element:
        if child.tag in ("failure", "error"):
            return (child.text or "").strip()
    return ""


def _case_status(element: ET.Element) -> str:
    for child in element:
        if child.tag in ("failure", "error"):
            return "failed"
        if child.tag in ("skipped", "pending"):
            return "skipped"
    return "passed"


def _selector_candidates(element: ET.Element) -> List[str]:
    name = element.get("name") or ""
    classname = element.get("classname") or ""
    file_name = element.get("file") or ""
    candidates: List[str] = []
    if file_name and name:
        candidates.append("%s::%s" % (file_name, name))
    if classname and name:
        candidates.append("%s::%s" % (classname, name))
        candidates.append("%s.%s" % (classname, name))
        candidates.append("%s#%s" % (classname, name))
    if file_name and classname and name:
        candidates.append("%s::%s::%s" % (file_name, classname, name))
    if name:
        candidates.append(name)
    # Keep order while removing duplicates.
    return list(dict.fromkeys(candidates))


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


def parse(artifact_path: Path, cases: Sequence[Dict[str, Any]]) -> Dict[str, Any]:
    if not artifact_path.is_file():
        raise AdapterError("JUnit artifact does not exist: %s" % artifact_path)
    try:
        root = ET.parse(str(artifact_path)).getroot()
    except ET.ParseError as exc:
        raise AdapterError("invalid JUnit XML: %s" % exc)

    mapping = _selector_map(cases)
    grouped: Dict[str, List[Dict[str, Any]]] = {}
    issues: List[Dict[str, Any]] = []

    for element in root.iter("testcase"):
        candidates = _selector_candidates(element)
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
                    "test_name": element.get("name") or "",
                }
            )
            continue

        status = _case_status(element)
        failure = _failure_text(element)
        duration_raw = element.get("time")
        try:
            duration_ms = int(round(float(duration_raw) * 1000)) if duration_raw else 0
        except ValueError:
            duration_ms = 0
        grouped.setdefault(matched_case, []).append(
            {
                "status": status,
                "selector": matched_selector or (candidates[0] if candidates else ""),
                "duration_ms": duration_ms,
                "failure_digest": hashlib.sha256(failure.encode("utf-8")).hexdigest() if failure else None,
            }
        )

    # Aggregate parameterized/duplicate testcases for one manifest case:
    # failure wins over skipped, and skipped wins over passed.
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
