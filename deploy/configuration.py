"""Three-way configuration reconciliation with compare-and-set and replica readback."""
import hashlib
import json
import re
from datetime import datetime
from typing import Any, Callable, Optional, Protocol

from projects import InventoryError

ABSENT = object()
BLOCKED = re.compile(r"nacos|password|token|credential|secret|connectionstring|certificate|keydirectory|"
                     r"dataprotection|signingkey|encryptionkey|contentroot|privatekey|accesskey|apikey|issuer|webroot|kestrel|clientid|"
                     r"^(site|home|api|urls|environment|diskroot|aspnetcore.*|dotnet.*)$", re.I)


def version(value: Any) -> str:
    payload = json.dumps(value, sort_keys=True, separators=(",", ":"), allow_nan=False)
    return hashlib.sha256(payload.encode()).hexdigest()


def validate(value: Any) -> None:
    if isinstance(value, list):
        for child in value:
            validate(child)
    if isinstance(value, dict):
        if len({k.casefold() for k in value}) != len(value):
            raise InventoryError("配置键重复")
        for name, item in value.items():
            if (not re.fullmatch("[A-Za-z][A-Za-z0-9.-]*", name)
                    or BLOCKED.search(re.sub("[.-]", "", name))):
                raise InventoryError("禁止敏感键或非法配置别名")
            validate(item)


def guard_retention(old: Any, new: Any, path: str = "") -> None:
    if isinstance(old, dict):
        for key, value in old.items():
            guard_retention(value, new.get(key, ABSENT) if isinstance(new, dict) else ABSENT, path + ":" + key)
    elif isinstance(old, list):
        for i, value in enumerate(old):
            guard_retention(value, new[i] if isinstance(new, list) and len(new) > i else ABSENT, f"{path}:{i}")
    elif "retention" in path.casefold() and (new is ABSENT or version(old) != version(new)):
        if type(old) not in (int, float) or type(new) not in (int, float) or new < old:
            raise InventoryError("保留期变更需要审批 " + path)


def reconcile(base: dict, current: dict, candidate: dict,
              overrides: Optional[dict[str, dict[str, str]]] = None) -> tuple[dict, dict]:
    for document in (base, current, candidate):
        validate(document)
    report: dict[str, list[str]] = {"preserved": [], "changed": []}

    def merge(path: str, old: Any, now: Any, new: Any) -> Any:
        if all(isinstance(v, dict) or v is ABSENT for v in (old, now, new)) and now is not ABSENT and new is not ABSENT:
            original = {} if old is ABSENT else old
            result = {}
            for key in sorted(original.keys() | now.keys() | new.keys()):
                child = merge(path + ":" + key if path else key, original.get(key, ABSENT),
                              now.get(key, ABSENT), new.get(key, ABSENT))
                if child is not ABSENT:
                    result[key] = child
            return result
        def same(left: Any, right: Any) -> bool:
            return left is right or (left is not ABSENT and right is not ABSENT and version(left) == version(right))
        if same(now, new):
            return new
        if same(old, new):
            report["preserved"].append(path)
            return now
        if not same(old, now):
            raise InventoryError("配置冲突 " + path)
        report["changed"].append(path)
        return new

    value = merge("", base, current, candidate)
    validate(value)
    guard_retention(base, value)
    guard_retention(current, value)
    if set(overrides or {}) != set(report["preserved"]):
        raise InventoryError("每项临时配置均需工单和到期说明")
    preserved = {}
    for path, note in (overrides or {}).items():
        try:
            if (path not in report["preserved"] or set(note) != {"ticket", "expiresAt"}
                    or not re.fullmatch("[A-Z]+-[0-9]+", note["ticket"])):
                raise ValueError()
            datetime.strptime(note["expiresAt"], "%Y-%m-%dT%H:%M:%SZ")
        except (TypeError, ValueError):
            raise InventoryError("临时配置缺少有效的到期说明或工单号") from None
        preserved[path] = dict(note)
    return value, {**report, "overrides": preserved}


class SnapshotStore(Protocol):
    def read(self) -> dict: ...
    def compare_exchange(self, expected: str, value: dict) -> bool: ...


def apply_snapshot(store: SnapshotStore, expected: dict, candidate: dict, replicas: int,
                   old_refs: list[str], refs: list[str], activate: Callable[[str, list[str]], list[str]]) -> str:
    validate(expected)
    validate(candidate)
    guard_retention(expected, candidate)
    before, after = version(expected), version(candidate)
    if replicas < 1 or not refs or not old_refs:
        raise InventoryError("缺少副本或密钥引用")
    if version(store.read()) != before:
        raise InventoryError("配置并发修改")
    if before == after and old_refs == refs:
        return before
    if before != after and not store.compare_exchange(before, candidate):
        raise InventoryError("配置并发修改")
    if version(store.read()) != after:
        raise InventoryError("写后摘要不符，暂停并核实实际状态")
    try:
        if activate(after, refs) == [after] * replicas and version(store.read()) == after:
            return after
    except Exception:
        pass
    if (not store.compare_exchange(after, expected) or version(store.read()) != before or
            activate(before, old_refs) != [before] * replicas):
        raise InventoryError("配置恢复未确认，保持维护状态")
    raise InventoryError("副本未就绪，已恢复前版配置")
