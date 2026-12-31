"""Standalone controller for fixed synthetic Docker jobs."""

from dataclasses import dataclass
import json
import os
from select import select
import subprocess
from time import monotonic


MAX_OUTPUT = 4096
DOCKER_TIMEOUT = 90
TIME_LIMIT = 5


@dataclass(frozen=True)
class Result:
    reason: str
    report: dict
    container: str
    fresh_workspace: bool


def _docker(*args: str) -> str:
    return subprocess.check_output(["docker", *args], text=True, timeout=DOCKER_TIMEOUT).strip()


def _execute(container: str) -> Result:
    # Start the workload timer on the first frame, separately from Docker startup.
    startup = b"fresh\n"
    data = bytearray()

    def result(reason: str, report: dict) -> Result:
        return Result(reason, report, container, data.startswith(startup))

    with subprocess.Popen(
        ["docker", "start", "--attach", container],
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
    ) as process:
        deadline = monotonic() + DOCKER_TIMEOUT
        try:
            while True:
                remaining = max(0, deadline - monotonic())
                if not select([process.stdout], [], [], remaining)[0]:
                    if not data.startswith(startup):
                        raise TimeoutError("Docker startup")
                    _docker("kill", container)
                    return result("time_limit", {})
                block = os.read(process.stdout.fileno(), 4096)
                if not block:
                    break
                if len(data) < len(startup) <= len(data) + len(block):
                    deadline = monotonic() + TIME_LIMIT
                data.extend(block)
                if len(data) > MAX_OUTPUT + len(startup):
                    _docker("kill", container)
                    return result("output_limit", {})
            code = process.wait(timeout=DOCKER_TIMEOUT)
        finally:
            if process.poll() is None:
                process.kill()

    if data.startswith(b"stale\n"):
        return result("dirty_workspace", {})
    if not data.startswith(startup):
        raise RuntimeError("Missing probe startup frame")
    if code and _docker("inspect", "-f", "{{.State.OOMKilled}}", container) == "true":
        return result("memory_limit", {})
    if code:
        return result("failed", {})
    return result("success", json.loads(data[len(startup):]))


def run(job: str) -> Result:
    if job not in ("sum", "sleep", "allocate", "print", "exception"):
        raise ValueError("Unknown probe")
    container = _docker(
        "create", "--pull=never", "--network=none", "--read-only",
        "--user=65534:65534", "--cap-drop=ALL", "--security-opt=no-new-privileges",
        "--log-driver=none", "--pids-limit=16", "--cpus=0.5",
        "--tmpfs=/work:rw,noexec,nosuid,nodev,size=1m,mode=1777",
        "--memory=64m", "--memory-swap=64m",
        "nexus-runner-probe:dev", job,
    )
    try:
        return _execute(container)
    finally:
        _docker("rm", "--force", container)
