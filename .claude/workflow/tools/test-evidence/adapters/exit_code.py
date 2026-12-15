"""Exit-code adapter for aggregate checks.

This adapter cannot produce per-case evidence.  It is intended for build,
typecheck, lint, and other commands whose result is an aggregate exit code.
"""

from __future__ import annotations

from typing import Any, Dict, List, Sequence


class AdapterError(Exception):
    pass


def build(exit_code: int, required_ids: Sequence[str], artifact: str) -> Dict[str, Any]:
    if not required_ids:
        raise AdapterError("exit-code profile has no required checks")
    status = "passed" if exit_code == 0 else "failed"
    checks: List[Dict[str, Any]] = []
    for check_id in required_ids:
        checks.append(
            {
                "check_id": check_id,
                "status": status,
                "exit_code": exit_code,
                "artifact": artifact,
                "retries": 0,
            }
        )
    return {"cases": [], "checks": checks, "issues": []}
