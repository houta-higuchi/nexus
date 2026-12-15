"""Render and atomically update the protected test-evidence block in State files."""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import atomic_write_text, dump_stdout, load_json, sha256_file  # noqa: E402


BEGIN_MARKER = "<!-- BEGIN TEST-EVIDENCE (generated; do not edit) -->"
END_MARKER = "<!-- END TEST-EVIDENCE -->"


class StateEvidenceError(Exception):
    pass


def _step_status(step: Dict[str, Any]) -> str:
    status = step.get("status")
    if status == "GREEN_OK":
        return "green_ok"
    if step.get("red_verdict") == "RED_OK":
        return "red_ok"
    if status in {"BLOCKED", "FAIL", "RED_INVALID"}:
        return "blocked"
    return "in_progress"


def _plan_block(summary: Dict[str, Any], summary_sha256: str) -> str:
    lines = [
        BEGIN_MARKER,
        "- change_id: %s" % summary.get("change_id", ""),
        "- evidence_summary_sha256: %s" % summary_sha256,
        "- latest_run: %s" % (summary.get("latest_run_id") or ""),
        "- latest_result_sha256: %s" % (summary.get("latest_result_sha256") or ""),
        "- latest_run_complete: %s" % str(bool(summary.get("latest_attempt_complete"))).lower(),
        "- plan_steps:",
    ]
    steps = summary.get("steps") or {}
    if steps:
        for step_id in sorted(steps):
            lines.append("  - %s: %s" % (step_id, _step_status(steps[step_id])))
    else:
        lines.append("  - none: in_progress")
    progress = summary.get("progress") or {}
    lines.extend(
        [
            "- progress:",
            "  - required: %s" % progress.get("required", 0),
            "  - observed: %s" % progress.get("observed", 0),
            "  - passed: %s" % progress.get("passed", 0),
            "  - failed: %s" % progress.get("failed", 0),
            "  - skipped: %s" % progress.get("skipped", 0),
            "  - missing: %s" % progress.get("missing", 0),
            "- verdict: %s" % _plan_verdict(summary),
        ]
    )
    lines.append(END_MARKER)
    return "\n".join(lines) + "\n"


def _plan_verdict(summary: Dict[str, Any]) -> str:
    final_verdict = summary.get("final_verdict")
    if final_verdict == "FINAL_PASS":
        return "PASS"
    if final_verdict == "FAIL":
        return "FAIL"
    if final_verdict == "BLOCKED":
        return "BLOCKED"
    return "pending"


def _test_cases_block(summary: Dict[str, Any], summary_sha256: str) -> str:
    final_verdict = summary.get("final_verdict")
    mapping = {"FINAL_PASS": "PASS", "FAIL": "FAIL", "BLOCKED": "BLOCKED"}
    if final_verdict not in mapping:
        raise StateEvidenceError("test-cases evidence requires a final verdict, got %r" % final_verdict)
    progress = summary.get("progress") or {}
    lines = [
        BEGIN_MARKER,
        "- change_id: %s" % summary.get("change_id", ""),
        "- evidence_summary_sha256: %s" % summary_sha256,
        "- latest_final_run: %s" % (summary.get("final_run_id") or ""),
        "- final_result_sha256: %s" % (summary.get("final_result_sha256") or ""),
        "- final_verdict: %s" % mapping[final_verdict],
        "- required: %s" % progress.get("required", 0),
        "- passed: %s" % progress.get("passed", 0),
        "- unverified: %s" % progress.get("unverified", 0),
        "- blocked: %s" % progress.get("blocked", 0),
        END_MARKER,
    ]
    return "\n".join(lines) + "\n"


def render_block(summary: Dict[str, Any], summary_sha256: str, kind: str) -> str:
    if kind == "plan":
        return _plan_block(summary, summary_sha256)
    if kind == "test-cases":
        return _test_cases_block(summary, summary_sha256)
    raise StateEvidenceError("kind must be plan or test-cases")


def extract_block(text: str) -> str:
    begin = text.find(BEGIN_MARKER)
    end = text.find(END_MARKER)
    if begin == -1 or end == -1 or end < begin:
        raise StateEvidenceError("TEST-EVIDENCE block is missing or malformed")
    return text[begin:end + len(END_MARKER)]


def replace_block(text: str, block: str) -> str:
    begin = text.find(BEGIN_MARKER)
    end = text.find(END_MARKER)
    if begin == -1 and end == -1:
        return text.rstrip() + "\n\n" + block
    if begin == -1 or end == -1 or end < begin:
        raise StateEvidenceError("malformed TEST-EVIDENCE markers in state file")
    end_index = end + len(END_MARKER)
    return text[:begin] + block.rstrip("\n") + text[end_index:]


def render_summary(summary_path: Path, kind: str) -> Dict[str, Any]:
    if not summary_path.is_file():
        raise StateEvidenceError("summary not found: %s" % summary_path)
    summary = load_json(summary_path)
    if not isinstance(summary, dict):
        raise StateEvidenceError("summary must be an object")
    summary_sha256 = sha256_file(summary_path)
    return {"block": render_block(summary, summary_sha256, kind), "summary_sha256": summary_sha256}


def verify_block(text: str, summary_path: Path, kind: str) -> Dict[str, Any]:
    rendered = render_summary(summary_path, kind)
    actual = extract_block(text).rstrip("\n")
    expected = rendered["block"].rstrip("\n")
    if actual != expected:
        raise StateEvidenceError(
            "TEST-EVIDENCE block does not match evidence-summary.json; regenerate it with state_evidence.py"
        )
    return {"block": rendered["block"], "summary_sha256": rendered["summary_sha256"]}


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description="Render, write, or verify the protected State test-evidence block")
    parser.add_argument("--summary", required=True)
    parser.add_argument("--kind", required=True, choices=["plan", "test-cases"])
    parser.add_argument("--state")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--verify", action="store_true")
    args = parser.parse_args(argv)
    try:
        summary_path = Path(args.summary).resolve()
        if args.write:
            if not args.state:
                raise StateEvidenceError("--state is required with --write")
            state_path = Path(args.state).resolve()
            if not state_path.is_file():
                raise StateEvidenceError("state file not found: %s" % state_path)
            rendered = render_summary(summary_path, args.kind)
            text = state_path.read_text(encoding="utf-8")
            updated = replace_block(text, rendered["block"])
            atomic_write_text(state_path, updated)
            dump_stdout(
                {
                    "status": "success",
                    "state_path": str(state_path),
                    "evidence_summary_sha256": rendered["summary_sha256"],
                }
            )
        elif args.verify:
            if not args.state:
                raise StateEvidenceError("--state is required with --verify")
            state_path = Path(args.state).resolve()
            if not state_path.is_file():
                raise StateEvidenceError("state file not found: %s" % state_path)
            text = state_path.read_text(encoding="utf-8")
            verified = verify_block(text, summary_path, args.kind)
            dump_stdout(
                {
                    "status": "success",
                    "state_path": str(state_path),
                    "evidence_summary_sha256": verified["summary_sha256"],
                }
            )
        else:
            rendered = render_summary(summary_path, args.kind)
            print(rendered["block"], end="")
        return 0
    except (StateEvidenceError, OSError, ValueError) as exc:
        dump_stdout({"status": "error", "error": str(exc)})
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
