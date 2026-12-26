#!/usr/bin/python3 -I
"""Unprivileged forced SSH command with an exact allowlist."""
import json
import os
import subprocess
import sys

command = os.environ.get("SSH_ORIGINAL_COMMAND", "")
role = os.path.basename(sys.argv[0])
if role not in ("nexus-deploy", "nexus-ops"):
    sys.exit(64)
if command == "status":
    state = subprocess.check_output(["/usr/bin/systemctl", "is-active", "docker.service"], timeout=5)
    print(json.dumps({"docker": state.decode().strip(), "role": role}))
elif command == "versions" and role == "nexus-ops":
    print(subprocess.check_output(["/usr/bin/dpkg-query", "-W", "docker.io", "docker-compose-v2", "restic"],
                                  timeout=5).decode().strip())
else:
    sys.exit(64)
