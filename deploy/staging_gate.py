#!/usr/bin/python3 -I
"""SSH forced command. No shell, file path or destination supplied by the client."""
import ipaddress
import os
from pathlib import Path
import subprocess
import sys


def allowed(command: str, address: str, ranges: list[str]) -> bool:
    if command not in ("status", "publish"):
        return False
    source = ipaddress.ip_address(address)
    return any(source in ipaddress.ip_network(net) for net in ranges)


if __name__ == "__main__":
    command = os.environ.get("SSH_ORIGINAL_COMMAND", "")
    peer = os.environ["SSH_CONNECTION"].split()[0]
    if not allowed(command, peer, Path("/etc/nexus-staging-sources").read_text().splitlines()):
        sys.exit(64)
    with subprocess.Popen(["/usr/bin/nc", "-N", "-U", "/run/nexus-staging.sock"],
                          stdin=subprocess.PIPE) as channel:
        assert channel.stdin is not None
        channel.stdin.write(command.encode() + b"\n")
        channel.stdin.flush()
        if command == "publish":
            import shutil
            shutil.copyfileobj(sys.stdin.buffer, channel.stdin, 1024 * 1024)
        channel.stdin.close()
        sys.exit(channel.wait())
