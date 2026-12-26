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
                    sudo=1, occupied=[], known=1, route=1, dns=1, apt=1, registry=1, ghcr=1, offline=0)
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
