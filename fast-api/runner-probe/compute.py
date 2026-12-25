"""Only loaded as the entry point of the development analysis image."""

import errno
import fcntl
import json
import os
from pathlib import Path
import resource
import signal
import sys
import time


def check_isolation() -> None:
    group = Path("/sys/fs/cgroup")
    if (os.getuid() != 65534 or os.environ or not Path("/.dockerenv").exists()
            or not os.statvfs("/").f_flag & os.ST_RDONLY
            or (group / "memory.max").read_text().strip() != "67108864"
            or (group / "memory.swap.max").read_text().strip() != "0"
            or (group / "cpu.max").read_text().strip() != "50000 100000"
            or (group / "pids.max").read_text().strip() != "8"):
        sys.exit(78)


def export(data: dict, path: str = "result.json", media_type: str = "application/json") -> None:
    print(json.dumps({"path": path, "type": media_type, "data": data}), flush=True)


def main() -> None:
    check_isolation()
    os.chdir("/work")
    request = json.load(sys.stdin)
    fd = os.memfd_create("input", os.MFD_ALLOW_SEALING)
    with os.fdopen(fd, "wb", closefd=False) as source:
        source.write(json.dumps(request["rows"]).encode())
    fcntl.fcntl(fd, fcntl.F_ADD_SEALS, fcntl.F_SEAL_WRITE | fcntl.F_SEAL_GROW |
                fcntl.F_SEAL_SHRINK | fcntl.F_SEAL_SEAL)
    # Linux charges process startup too. Grant at least one full second to the job.
    soft = int(time.process_time()) + 2
    resource.setrlimit(resource.RLIMIT_CPU, (soft, soft + 1))
    print("ready", flush=True)
    signal.setitimer(signal.ITIMER_PROF, 0.5)
    try:
        exec(request["code"], {"json": json, "INPUT": f"/proc/self/fd/{fd}", "export": export})
    except SyntaxError:
        sys.exit(74)
    except TypeError:
        sys.exit(75)
    except OSError as error:
        if error.errno == errno.ENOSPC:
            sys.exit(72)
        if error.errno == errno.EAGAIN:
            sys.exit(73)
        raise


if __name__ == "__main__":
    main()
