"""Offline development controller. Never import or run submitted code on the host."""

import json
import math
import os
import re
import subprocess
import sys
from functools import cache
from select import select
from threading import Event, Lock, Thread
from time import monotonic
from typing import Optional

from runner import _docker


@cache
def verify_image() -> str:
    engine = json.loads(_docker("info", "--format", "{{json .}}"))
    if engine["CgroupVersion"] != "2" or not all(engine[key] for key in (
        "MemoryLimit", "SwapLimit", "CpuCfsPeriod", "CpuCfsQuota", "PidsLimit",
    )) or not any("seccomp" in option for option in engine["SecurityOptions"]):
        raise RuntimeError("Unsupported engine")
    image = json.loads(_docker("image", "inspect", "nexus-analysis:dev"))[0]
    if image["Config"].get("Volumes"):
        raise RuntimeError("Image with volumes")
    return image["Id"]


_active = set()
_lock = Lock()


def analyze(image: str, tenant: str, code: str, rows: list, cancel: Optional[Event] = None) -> dict:
    with _lock:
        if tenant in _active or len(_active) >= 2:
            return {"reason": "concurrency_limit"}
        _active.add(tenant)
    try:
        return _run(image, code, rows, cancel or Event())
    finally:
        with _lock:
            _active.remove(tenant)


def _run(image: str, code: str, rows: list, cancel: Event) -> dict:
    if image != verify_image():
        return {"reason": "unavailable"}
    payload = json.dumps({"code": code, "rows": rows}, ensure_ascii=False, allow_nan=False).encode()
    if len(payload) > 1200000:
        return {"reason": "invalid_input"}
    container = _docker(
        "create", "--pull=never", "--network=none", "--read-only", "--init",
        "--user=65534:65534", "--cap-drop=ALL", "--security-opt=no-new-privileges",
        "--log-driver=none", "--pids-limit=8", "--cpus=0.5", "--ipc=none",
        "--tmpfs=/work:rw,noexec,nosuid,nodev,size=1m,mode=1777",
        "--memory=64m", "--memory-swap=64m", "--label=nexus.analysis",
        "--cgroupns=private", "--ulimit=nofile=128:128", "-i", image,
    )
    try:
        return _execute(container, image, payload, cancel)
    finally:
        _docker("rm", "--force", container)


def _execute(container: str, image: str, payload: bytes, cancel: Event) -> dict:
    output = bytearray()
    ready = b"ready\n"
    with subprocess.Popen(
        ["docker", "start", "-ai", container], stdin=subprocess.PIPE,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
    ) as process:
        try:
            payload = memoryview(payload)
            deadline = monotonic() + 60
            while True:
                if cancel.is_set():
                    return {"reason": "cancelled"}
                remaining = deadline - monotonic()
                if remaining <= 0:
                    return {"reason": "time_limit" if output.startswith(ready) else "unavailable"}
                reads, writes, _ = select([process.stdout], [process.stdin] if payload else [],
                                          [], min(remaining, 0.2))
                if writes:
                    written = os.write(process.stdin.fileno(), payload[:4096])
                    payload = payload[written:]
                    if not payload:
                        process.stdin.close()
                if not reads:
                    continue
                block = os.read(process.stdout.fileno(), 4096)
                if not block:
                    break
                first = len(output) < len(ready)
                output.extend(block)
                if first and output.startswith(ready):
                    deadline = monotonic() + 15
                if len(output) > 16384 + len(ready):
                    return {"reason": "output_limit"}
            status = process.wait(timeout=10)
        finally:
            if process.poll() is None:
                process.kill()
    if not output.startswith(ready):
        return {"reason": "unavailable"}
    if status:
        if _docker("inspect", "-f", "{{.State.OOMKilled}}", container) == "true":
            return {"reason": "memory_limit"}
        reasons = {72: "disk_limit", 73: "process_limit", 152: "cpu_limit", 155: "cpu_limit"}
        if output == ready:
            reasons.update({74: "syntax_error", 75: "type_error"})
        return {"reason": reasons.get(status, "failed")}
    try:
        envelope = json.loads(output[len(ready):].decode(), object_pairs_hook=_unique)
        if _valid(envelope):
            return {"reason": "success", "image": image, "data": envelope["data"]}
    except (ValueError, RecursionError, OverflowError):
        pass
    return {"reason": "invalid_output"}


def _unique(items: list) -> dict:
    obj = dict(items)
    if len(items) != len(obj):
        raise ValueError("Duplicate key")
    return obj


def _valid(envelope: object) -> bool:
    if not isinstance(envelope, dict) or envelope.keys() != {"path", "type", "data"}:
        return False
    if envelope["path"] != "result.json" or envelope["type"] != "application/json":
        return False
    data = envelope["data"]
    if not isinstance(data, dict) or data.keys() != {"metrics", "rows"}:
        return False
    metrics, rows = data["metrics"], data["rows"]
    return (isinstance(metrics, dict) and 1 <= len(metrics) <= 64
            and all(re.fullmatch(r"[a-zA-Z][a-zA-Z0-9_]{0,47}", key)
                    and type(value) in {int, float} and math.isfinite(value)
                    and abs(value) <= 9007199254740991 for key, value in metrics.items())
            and isinstance(rows, list) and len(rows) <= 1024
            and all(type(row) is int and 1 <= row <= 2147483647 for row in rows))


def serve(expected: str) -> None:
    """The private pipe belongs to the trusted development harness, never to a model."""
    image = verify_image()
    if image != expected:
        return
    pending = {}
    lock = Lock()

    def execute(key: str, job: dict, cancel: Event) -> None:
        try:
            result = analyze(image, job["tenant"], job["code"], job["rows"], cancel)
        except (OSError, subprocess.SubprocessError, ValueError, RecursionError):
            result = {"reason": "unavailable"}
        with lock:
            pending.pop(key)
            print(json.dumps({"id": key, **result}), flush=True)

    print(json.dumps({"image": image}), flush=True)
    try:
        while line := sys.stdin.buffer.readline(1100000):
            if not line.endswith(b"\n"):
                break
            job = json.loads(line, object_pairs_hook=_unique)
            key = job["id"]
            if not isinstance(key, str) or not re.fullmatch(r"[a-f0-9-]{36}", key):
                break
            with lock:
                if job.keys() == {"id", "cancel"} and job["cancel"] is True:
                    if key in pending:
                        pending[key].set()
                    continue
                if (job.keys() != {"id", "tenant", "code", "rows"} or key in pending
                        or not isinstance(job["tenant"], str) or not 0 < len(job["tenant"]) <= 128
                        or not isinstance(job["code"], str) or not 0 < len(job["code"]) <= 4096
                        or not isinstance(job["rows"], list)
                        or not all(isinstance(row, dict) for row in job["rows"])):
                    break
                if len(pending) >= 2:
                    print(json.dumps({"id": key, "reason": "concurrency_limit"}), flush=True)
                    continue
                pending[key] = Event()
                Thread(target=execute, args=(key, job, pending[key])).start()
    finally:
        with lock:
            for event in pending.values():
                event.set()


if __name__ == "__main__":
    serve(sys.argv[1])
