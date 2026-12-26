import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))


class CloudTests(unittest.TestCase):
    def test_ssh_grants_are_restricted_to_exact_source_and_role(self):
        from cloud_host import grant
        key = "ssh-ed25519 " + "a" * 68
        for role in ("deploy", "ops"):
            line = grant(role, "192.0.2.10", key)
            self.assertIn('restrict,from="192.0.2.10"', line)
            self.assertIn('command="/usr/local/bin/nexus-' + role + '"', line)
            self.assertNotIn("port-forwarding", line)
        for role, address, pub in [("root", "192.0.2.10", key), ("ops", "*", key),
                                    ("deploy", "192.0.2.10", key + "\n" + key)]:
            with self.assertRaises(ValueError):
                grant(role, address, pub)

    def test_private_socket_limits_source_and_target(self):
        from cloud_data import socket_unit
        unit = socket_unit("10.2.0.1", "10.2.0.2", 5432)
        for field in ("ListenStream=10.2.0.1:5432", "IPAddressAllow=10.2.0.2/32", "IPAddressDeny=any"):
            self.assertIn(field, unit)
        for args in [("0.0.0.0", "10.2.0.2", 5432), ("10.2.0.1", "8.8.8.8", 6379),
                     ("10.2.0.1", "10.2.0.2", 22), ("10.2.0.1", "10.2.0.1", 6379)]:
            with self.assertRaises(ValueError):
                socket_unit(*args)

    def test_data_relay_is_fixed_and_independent_from_operator_keys(self):
        from cloud_data import relay_grant
        key = "ssh-ed25519 " + "a" * 68
        line = relay_grant("10.2.0.2", key, 5432)
        self.assertIn('restrict,from="10.2.0.2"', line)
        self.assertIn('command="/usr/bin/nc -N 127.0.0.1 5432"', line)
        with self.assertRaises(ValueError):
            relay_grant("10.2.0.2", key, 22)

    def test_delivery_requires_verified_nine_artifacts_and_full_revision(self):
        from cloud_release import candidate
        from tempfile import TemporaryDirectory
        with TemporaryDirectory() as tmp:
            base = Path(tmp)
            (base / "built.json").write_text("{}")
            for source in ("branch", "a" * 40):
                (base / "commit").write_text(source)
                with self.assertRaises(ValueError):
                    candidate(base)
            self.assertFalse((base / "delivery.tar.gz").exists())

    def test_private_ingress_refuses_unknown_hosts_and_checks_upstream_tls(self):
        from cloud_apps import ingress
        config = ingress().decode()
        self.assertIn("ssl_reject_handshake on", config)
        for site in ("sso", "iam", "file"):
            self.assertIn("server_name " + site + ".localhost;", config)
        self.assertIn("proxy_ssl_verify on", config)
        self.assertNotIn("proxy_pass http://", config)
        self.assertNotIn("proxy_pass https://$", config)

    def test_browser_forwarder_is_loopback_only_and_has_no_shell(self):
        from private_site import BIND
        from cloud_host import site_grant
        self.assertEqual(("127.0.0.1", 18443), BIND)
        line = site_grant("192.0.2.4", "ssh-ed25519 " + "b" * 68)
        self.assertIn('restrict,from="192.0.2.4",command="/usr/bin/nc -N 127.0.0.1 18443"', line)
        self.assertNotIn("port-forwarding", line)

    def test_only_fixed_images_and_pinned_ssh_are_used_for_bootstrap(self):
        import json
        import re
        directory = Path(__file__).resolve().parents[1]
        locks = json.loads((directory / "inventory/cloud-images.json").read_text())
        self.assertEqual({"postgres", "redis", "nginx", "signoz", "nacos-server",
                          "clickhouse-server", "signoz-otel-collector", "haproxy"}, set(locks))
        for image in locks.values():
            self.assertRegex(image, r"^mirror[.]ccs[.]tencentyun[.]com/[a-z0-9-]+/[a-z0-9-]+@sha256:[a-f0-9]{64}$")
        for name in ("preflight.py", "cloud_data.py"):
            source = (directory / name).read_text()
            self.assertNotIn("StrictHostKeyChecking=no", source)
            self.assertIsNotNone(re.search("StrictHostKeyChecking=yes", source))

    def test_wrong_signature_cannot_import_or_publish_a_candidate(self):
        import base64
        import hashlib
        import subprocess
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        from cloud_receive import receive
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "releases").mkdir()
            (root / "certificates").mkdir()
            archive = root / "releases/candidate.tar.gz"
            archive.write_bytes(b"damaged")
            key = root / "sign"
            subprocess.run(["openssl", "genpkey", "-algorithm", "ED25519", "-out", key], check=True)
            public = subprocess.check_output(["openssl", "pkey", "-in", key, "-pubout"]).decode()
            with patch("cloud_receive.ROOT", root), self.assertRaises(subprocess.CalledProcessError):
                receive({"public": public, "source": "1"*40, "signature": base64.b64encode(b"invalid").decode(),
                         "sha": "sha256:" + hashlib.sha256(archive.read_bytes()).hexdigest()})
            self.assertEqual([archive], list(archive.parent.iterdir()))

    def test_containerd_manifest_and_config_ids_must_resolve_to_same_layers(self):
        import hashlib
        import json
        from unittest.mock import patch
        from cloud_receive import verified_images
        config = b'{"rootfs":{"diff_ids":["layer"]}}'
        expected = "sha256:" + hashlib.sha256(config).hexdigest()
        manifest = json.dumps({"config": {"digest": expected}}).encode()
        identifier = "sha256:" + hashlib.sha256(manifest).hexdigest()
        release = {"source": "a" * 40, "configs": {"Example": expected}}
        def inspect(layer):
            return json.dumps([{"Id": identifier, "Descriptor": {"digest": identifier},
                                "Os": "linux", "Architecture": "amd64", "RootFS": {"Layers": [layer]}}]).encode()
        with patch("cloud_receive.run", side_effect=[inspect("layer"), manifest, config]):
            self.assertEqual("nexus/example:" + "a" * 40, verified_images(release)["Example"])
        for layer, content, settings in (("changed", manifest, config), ("layer", b"wrong", config),
                                         ("layer", manifest, b"wrong")):
            with patch("cloud_receive.run", side_effect=[inspect(layer), content, settings]):
                with self.assertRaises(ValueError):
                    verified_images(release)
