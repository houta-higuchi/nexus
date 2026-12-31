"""Offline comparison of a controlled DNS observation with the Shanghai plan."""
from datetime import datetime, timezone
from ipaddress import IPv4Address, IPv4Network
from typing import Any, Optional

from cloud_apps import APEX, DOMAIN_HOSTS


RECORD_TYPES = ("A", "AAAA", "CNAME")
CONDITIONS = ("#278", "dnsControl", "icp", "tencentAccess", "recoveryChannel", "authorization")
PURPOSES = {
    APEX: "导航到 SSO",
    DOMAIN_HOSTS["sso"]: "统一登录门户",
    DOMAIN_HOSTS["iam"]: "IAM 管理后台",
    DOMAIN_HOSTS["file"]: "File 管理后台",
}


def fields(value: Any) -> dict[str, Any]:
    return value if isinstance(value, dict) else {}


def checked_at(value: Any) -> Optional[str]:
    if not isinstance(value, str):
        return None
    try:
        timestamp = datetime.strptime(value, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
    except ValueError:
        return None
    if timestamp > datetime.now(timezone.utc):
        return None
    return timestamp.strftime("%Y-%m-%dT%H:%M:%SZ")


def assess(host: str, observation: dict[str, Any], target: str) -> tuple[str, Optional[bool], str]:
    if observation.keys() - {"checkedAt", "otherUse", *RECORD_TYPES}:
        return "unknown", None, "review"
    if not isinstance(observation.get("otherUse"), bool):
        return "unknown", None, "review"
    answers = [observation.get(kind) for kind in RECORD_TYPES]
    absent = all(answer == "NXDOMAIN" for answer in answers)
    if not absent and not all(isinstance(answer, list) for answer in answers):
        return "query-failed", None, "retry"
    if observation.get("otherUse") is True or (not absent and (observation["AAAA"] or observation["CNAME"])):
        return "conflict", observation["A"] == [target], "review"
    if absent or not observation["A"]:
        return "missing", False, "review" if host == APEX else "add-A"
    if observation["A"] != [target]:
        return "conflict", False, "review"
    return "matched", True, "keep"


def target_address(nodes: dict[str, Any], source: str) -> Optional[str]:
    address = fields(nodes.get("B")).get("address")
    if not isinstance(address, str):
        return None
    try:
        ip = IPv4Address(address)
    except ValueError:
        return None
    if source == "sample":
        ranges = ("192.0.2.0/24", "198.51.100.0/24", "203.0.113.0/24")
        return str(ip) if any(ip in IPv4Network(block) for block in ranges) else None
    if source == "snapshot" and ip.is_global and not ip.is_multicast:
        return str(ip)
    return None


def precheck(snapshot: Any, plan: dict[str, Any]) -> dict[str, Any]:
    snapshot = fields(snapshot)
    source = snapshot.get("source")
    if source not in ("sample", "snapshot"):
        source = "unknown"
    target = target_address(fields(snapshot.get("nodes")), source)
    if "nginx" not in plan["nodes"]["B"]["services"]:
        target = None
    dns = fields(snapshot.get("dns"))
    records = []
    for host, purpose in PURPOSES.items():
        observation = fields(dns.get(host))
        checked = checked_at(observation.get("checkedAt"))
        if checked is None or target is None:
            status, matched, action = "unknown", None, "review"
        else:
            status, matched, action = assess(host, observation, target)
        records.append({
            "host": host, "type": "A", "purpose": purpose, "checkedAt": checked,
            "observedTypes": [kind for kind in RECORD_TYPES
                              if isinstance(observation.get(kind), list) and observation[kind]],
            "pointsToB": matched, "status": status, "action": action,
        })
    supplied = snapshot.get("conditions", {})
    conditions = {}
    for key in CONDITIONS:
        value = supplied.get(key) if isinstance(supplied, dict) else None
        conditions[key] = value if isinstance(value, bool) else "unknown"
    return {
        "source": source, "target": "B", "targetKnown": target is not None,
        "records": records, "conditions": conditions,
        "accessMode": "private", "publicAcceptance": "BLOCKED",
        "ok": all(r["status"] == "matched" for r in records)
              and all(value is True for value in conditions.values()),
    }
