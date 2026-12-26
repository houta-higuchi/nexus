"""Integration Test for the CLI, using two disposable local Ubuntu SSH endpoints."""
import json
import secrets
import subprocess
import sys
import time
import unittest
from contextlib import ExitStack
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]


def docker(*args: str, data: bytes = b"") -> str:
    return subprocess.check_output(["docker", *args], input=data, timeout=90).decode().strip()


class SshPair(unittest.TestCase):
    def test_read_only_and_fail_closed(self):
        with ExitStack() as stack:
            folder = Path(stack.enter_context(TemporaryDirectory()))
            key = folder / "local"
            subprocess.check_call(["ssh-keygen", "-q", "-t", "ed25519", "-f", str(key), "-N", ""])
            network = "nexus-verify-" + secrets.token_hex(5)
            docker("network", "create", network)
            stack.callback(docker, "network", "rm", network)
            targets = {}
            containers = []
            for node in "AB":
                container = docker("run", "-d", "--network", network, "-p", "127.0.0.1::22",
                                   "nexus-preflight:offline")
                containers.append(container)
                stack.callback(docker, "rm", "-f", container)
                docker("exec", "-i", container, "sh", "-ec",
                       "umask 077; cat >/home/ubuntu/.ssh/authorized_keys; chown ubuntu:ubuntu /home/ubuntu/.ssh/authorized_keys",
                       data=key.with_suffix(".pub").read_bytes())
                port = int(docker("port", container, "22/tcp").split(":")[-1])
                for _ in range(60):
                    if docker("exec", container, "sh", "-c", "test ! -s /etc/ssh/ssh_host_ed25519_key.pub || echo ready"):
                        break
                    time.sleep(1)
                host_key = docker("exec", container, "ssh-keygen", "-lf", "/etc/ssh/ssh_host_ed25519_key.pub")
                address = docker("inspect", "-f", "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}", container)
                targets[node] = dict(address="127.0.0.1", private=address, user="ubuntu", port=port,
                                     fingerprint=host_key.split()[1], key=str(key))

            def snapshot():
                return [docker("exec", c, "sh", "-ec",
                               "sha256sum /var/lib/dpkg/status /etc/ssh/ssh_host_* /home/ubuntu/.ssh/authorized_keys; "
                               "ls -la /opt /etc/ufw 2>/dev/null || true; cat /proc/net/ip_tables_names 2>/dev/null || true")
                        for c in containers]

            def probe():
                proc = subprocess.run([ROOT / "deploy/nexus", "preflight"], input=json.dumps(targets),
                                      capture_output=True, text=True, timeout=140)
                for field in ("fingerprint", "key", "private"):
                    self.assertNotIn(str(targets["A"][field]), proc.stdout + proc.stderr)
                result = json.loads(proc.stdout)
                self.assertEqual(0 if result["ok"] else 1, proc.returncode)
                return result["nodes"]

            before = snapshot()
            report = probe()
            for node in "AB":
                print(node, report[node]["blocked"], report[node].get("facts", {}).get("freeMB"), flush=True)
                self.assertIn("facts", report[node])
                self.assertEqual("24.04", report[node]["facts"]["ubuntu"])
                self.assertIn("sudo", report[node]["facts"]["software"])
                self.assertIn(22, report[node]["facts"]["occupied"])
                role_package = "postgresql-client-16" if node == "A" else "certbot"
                self.assertEqual("missing", report[node]["packages"][role_package]["action"])
                self.assertEqual(1, report[node]["facts"]["route"])
                self.assertEqual(report[node]["facts"]["freeMB"] < 10240, "disk" in report[node]["blocked"])
                self.assertTrue(set(report[node]["blocked"]) <= {"registry", "ghcr", "packages", "dns", "disk", "apt-signature"})
            self.assertEqual(before, snapshot())
            targets["A"]["fingerprint"] = "SHA256:" + "A" * 43
            docker("exec", containers[1], "sh", "-ec",
                   "mkdir /opt/nexus; touch /opt/nexus/existing; "
                   "gpasswd -d ubuntu sudo >/dev/null 2>&1 || true; "
                   "rm -f /etc/sudoers.d/test-ubuntu; "
                   "/usr/sbin/sshd -p 8443 -o PidFile=/run/test-sshd.pid -o PasswordAuthentication=no")
            before = snapshot()
            report = probe()
            self.assertIn("主机指纹不匹配", report["A"]["blocked"])
            self.assertIn("unknown-data", report["B"]["blocked"])
            self.assertIn("permission", report["B"]["blocked"])
            self.assertIn("port", report["B"]["blocked"])
            self.assertIn(8443, report["B"]["facts"]["occupied"])
            self.assertEqual([8443], report["B"]["conflictingPorts"])
            self.assertEqual("identity", report["A"]["stage"])
            self.assertEqual(before, snapshot())


if __name__ == "__main__":
    unittest.main()
