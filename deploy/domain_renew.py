"""Renew the B ingress from a trusted, operator-owned Certbot lineage."""
import logging
import secrets
import shlex
import subprocess
from pathlib import Path
from typing import Callable, Optional, Sequence

from cloud_apps import APEX
from domain_entry import Gate, render


def certbot(home: Path, command: Sequence[str], gate: Gate) -> Path:
    """Run a trusted Certbot renew command with home mounted at /etc/letsencrypt."""
    hook = f"""set -eu
umask 077
test "$RENEWED_LINEAGE" = /etc/letsencrypt/live/{APEX}
cd /etc/letsencrypt
mkdir -p deployed
for name in fullchain.pem privkey.pem; do
    cp -L "$RENEWED_LINEAGE/$name" "deployed/.$name"
    mv "deployed/.$name" "deployed/$name"
done"""
    subprocess.run([*command, "--deploy-hook", "sh -c " + shlex.quote(hook)], check=True, capture_output=True, timeout=600)
    # certonly does not create a handoff. A not-due renew skips the hook.
    active = gate.root / "entry/current"
    live = home / "live" / APEX
    names = ("fullchain.pem", "privkey.pem")
    if all((active / name).read_bytes() == (live / name).read_bytes() for name in names):
        return active
    # Certbot may report success despite a hook failure. Keep a successful handoff
    # available for retries if a previous deployment failed after issuance.
    deployed = home / "deployed"
    for name in names:
        if (deployed / name).read_bytes() != (live / name).read_bytes():
            raise ValueError("续签交付不完整")
    return deployed


def renew(gate: Gate, obtain: Callable[[], Path]) -> None:
    try:
        gate.update(lambda: _stage(gate, obtain()))
    except ValueError as error:
        logging.getLogger("domain-renew").error("%s %s", APEX, error)
        raise


def _stage(gate: Gate, lineage: Path) -> Optional[str]:
    version = "renew-" + secrets.token_hex(8)
    entry = gate.root / "entry"
    material = {name: (lineage / name).read_bytes() for name in ("fullchain.pem", "privkey.pem")}
    if all((entry / "current" / name).read_bytes() == value for name, value in material.items()):
        return None
    candidate = entry / version
    candidate.mkdir(mode=0o700)
    for name, value in material.items():
        (candidate / name).write_bytes(value)
    (candidate / "privkey.pem").chmod(0o600)
    (candidate / "upstream-ca.pem").write_bytes((entry / "current/upstream-ca.pem").read_bytes())
    (candidate / "nginx.conf").write_bytes(render(version))
    return version
