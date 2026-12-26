"""Read-only comparison of installed Ubuntu packages with the two deployment roles."""
import re

from projects import InventoryError

COMMON = ("ca-certificates", "curl", "gnupg", "restic", "systemd", "ufw", "logrotate")
ROLES = {"A": "postgresql-client-16", "B": "certbot"}
DOCKER = (("docker.io", "docker-compose-v2"), ("docker-ce", "docker-compose-plugin"))
TIME = ("systemd-timesyncd", "chrony")
PROBE_PACKAGES = (*COMMON, *ROLES.values(), *TIME, *DOCKER[0], *DOCKER[1], "sudo", "iproute2", "openssh-server")


def compare_packages(node: str, installed: dict[str, str]) -> dict[str, dict[str, str]]:
    if node not in ROLES:
        raise InventoryError("未知安装目标")
    result = {}

    def check(name: str, major: str = "", conflict: bool = False) -> None:
        version = installed.get(name, "")
        matches = not major or re.match(r"^(?:[0-9]+:)?" + major + r"(?:[.+~-]|$)", version)
        action = "missing" if not version else "reuse" if matches else "conflict"
        result[name] = {"expected": major + ".x" if major else "installed",
                        "detected": version, "action": "conflict" if conflict else action}

    for name in COMMON:
        check(name)
    check(ROLES[node], "16" if node == "A" else "")
    clocks = [name for name in TIME if name in installed]
    for name in clocks or [TIME[0]]:
        check(name, conflict=len(clocks) > 1)
    channels = [pair for pair in DOCKER if set(pair).intersection(installed)]
    for engine, compose in channels or [DOCKER[0]]:
        check(engine, conflict=len(channels) > 1)
        check(compose, "2", conflict=len(channels) > 1)
    return result
