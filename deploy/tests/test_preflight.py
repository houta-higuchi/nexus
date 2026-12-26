import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy"))
from preflight import assess, inspect_host


class PreflightTests(unittest.TestCase):
    def test_refuses_real_credentials_and_untrusted_targets_before_connecting(self):
        with TemporaryDirectory() as folder:
            path = Path(folder) / "key"
            path.write_text("sentinel")
            target = dict(address="127.0.0.1", port=22, user="ubuntu", key=str(path),
                          private="10.1.1.2", fingerprint="ssh-rsa sentinel")
            with self.assertRaisesRegex(ValueError, "指纹") as ex:
                inspect_host(target, "10.1.1.3")
            self.assertNotIn("sentinel", str(ex.exception))

    def test_separate_errors_do_not_hide_offline_availability(self):
        data = dict(ubuntu="24.04", arch="amd64", cpu=2, memoryMB=2500, freeMB=25000, epoch=2000,
                    sudo=1, occupied=[], known=1, route=1, dns=1, apt=1, registry=1, ghcr=1, offline=0,
                    archive="ubuntu", registryHttp=401, ghcrHttp=401, aptSigned=1)
        self.assertEqual([], assess(data, {443}, 2000))
        for key, invalid, reason in [("sudo", 0, "permission"), ("known", 0, "unknown-data"),
                                     ("freeMB", 128, "disk"), ("occupied", [443], "port"),
                                     ("route", 0, "private-route"), ("epoch", 2400, "clock")]:
            self.assertIn(reason, assess({**data, key: invalid}, {443}, 2000))
        self.assertIn("ghcr", assess({**data, "ghcr": 0, "offline": 1}, {443}, 2000))

    def test_access_table_accepts_console_output_without_echoing_keys(self):
        from preflight import access_table
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            sample = folder / 'ssh-access.local.md'
            for name in "AB":
                path = folder / name
                path.touch(mode=0o600)
            sample.write_text(f"""
| 公网 IPv4 | 192.0.2.1 | 192.0.2.2 |
| 私网 IPv4 | 10.0.1.1 | 10.0.1.2 |
| SSH 登录用户名 | ubuntu | ubuntu |
| SSH 端口 | 22 | 22 |
| 本机 SSH 密钥文件路径 | {folder}/A | {folder}/B |
| SSH 主机公钥指纹 | 256 SHA256:{'a'*43} root@A (ED25519) | SHA256:{'b'*43} |
""")
            sample.chmod(0o600)
            self.assertEqual(access_table(sample)["A"]["fingerprint"], "SHA256:"+"a"*43)
            sample.write_text(sample.read_text().replace("ED25519", "RSA"))
            with self.assertRaisesRegex(ValueError, "指纹"):
                access_table(sample)

    def test_two_nodes_cannot_share_the_same_host_identity(self):
        from preflight import preflight
        from unittest.mock import patch
        with TemporaryDirectory() as folder, patch("preflight.subprocess.run") as run:
            path = Path(folder) / "key"
            path.touch(mode=0o600)
            target = dict(address="127.0.0.1", port=22, user="ubuntu", key=str(path),
                          private="10.1.1.2", fingerprint="SHA256:" + "A"*43)
            with self.assertRaisesRegex(ValueError, "指纹"):
                preflight({"A": target, "B": {**target, "port": 23, "private": "10.1.1.3"}}, {})
            run.assert_not_called()

    def test_target_release_has_distinct_resource_and_transport_checks(self):
        from preflight import parse_probe
        data = parse_probe("""ubuntu=26.04
arch=amd64
cpu=4
memoryMB=7134
totalMB=7680
epoch=12345
freeMB=51521
mount=/ / 51521
mount=/var/lib/docker /docker 12000
sudo=1
known=1
route=1
dns=1
apt=1
registry=0
ghcr=1
offline=0
timeSync=1
aptSigned=1
archive=tencent
mcr=1
ghcrHttp=401
registryHttp=401
""")
        self.assertEqual(7680, data["totalMB"])
        self.assertEqual(401, data["ghcrHttp"])
        self.assertEqual(["registry"], assess(data, set(), 12345))
        self.assertEqual([], assess({**data, "registry": 1}, set(), 12345))
        for key, invalid, reason in [("ubuntu", "26.10", "ubuntu"), ("timeSync", 0, "time-sync"),
                                     ("aptSigned", 0, "apt-signature"), ("ghcrHttp", 403, "ghcr"),
                                     ("registryHttp", 503, "registry")]:
            with self.subTest(key=key):
                self.assertIn(reason, assess({**data, "registry": 1, key: invalid}, set(), 12345))
        from preflight import registry_path, HAPROXY_INDEX
        self.assertIn("sha256:" + HAPROXY_INDEX, (ROOT / "aspnet-core/observability/ingestion.yaml").read_text())
        mirror = {**data, **parse_probe("archive=tencent\nmirrorVerified=1")}
        self.assertEqual("tencent-mirror", registry_path(mirror))
        self.assertEqual([], assess(mirror, set(), 12345))
        self.assertEqual("docker-hub", registry_path({**mirror, "registry": 1}))
        for override in ({"archive": "ubuntu"}, {"mirrorVerified": 0}, {"mirrorVerified": 2}):
            self.assertIn("registry", assess({**mirror, **override}, set(), 12345))
        self.assertIn("packages", assess({**data, "archive": "unconfirmed"}, set(), 12345))
        data["mounts"]["/var/lib/docker"]["freeMB"] = 256
        self.assertIn("disk", assess(data, set(), 12345))

    def test_fingerprint_and_host_conflicts_stay_separate_and_redacted(self):
        import base64
        import hashlib
        import json
        from subprocess import CompletedProcess
        from unittest.mock import patch
        from preflight import preflight

        public = base64.b64encode(b"example-key").decode()
        fingerprint = base64.b64encode(hashlib.sha256(b"example-key").digest()).decode().rstrip("=")
        scan = CompletedProcess([], 0, f"host ssh-ed25519 {public}\n")
        probe = CompletedProcess([], 0, """ubuntu=26.04
arch=amd64
memoryMB=3500
epoch=2000
freeMB=128
port=20FB
sudo=0
known=0
route=1
dns=1
apt=1
archive=ubuntu
aptSigned=1
registry=1
ghcr=1
ghcrHttp=401
registryHttp=401
secret=sentinel
""")
        with TemporaryDirectory() as tmp, patch("preflight.time.time", return_value=2000), \
                patch("preflight.subprocess.run", side_effect=[scan, scan, probe]) as run:
            key = Path(tmp) / "sentinel"
            key.touch(mode=0o600)
            target = dict(address="192.0.2.1", port=22, user="ubuntu", key=str(key),
                          private="10.0.1.1", fingerprint="SHA256:" + "A"*43)
            targets = {"A": target, "B": {**target, "address": "192.0.2.2", "private": "10.0.1.2",
                                          "fingerprint": "SHA256:" + fingerprint}}
            plan = {"nodes": {"B": {"services": {"edge": {"ports": [8443]}}}}}
            result = preflight(targets, plan)
            self.assertFalse(result["ok"])
            self.assertEqual(["ssh-keyscan", "ssh-keyscan", "ssh"], [c.args[0][0] for c in run.call_args_list])
            self.assertEqual("identity", result["nodes"]["A"]["stage"])
            self.assertEqual("preflight", result["nodes"]["B"]["stage"])
            self.assertCountEqual(["unknown-data", "permission", "disk", "port"], result["nodes"]["B"]["blocked"])
            self.assertEqual([8443], result["nodes"]["B"]["conflictingPorts"])
            for secret in ("sentinel", fingerprint, public, "192.0.2.", "10.0.1."):
                self.assertNotIn(secret, json.dumps(result))
