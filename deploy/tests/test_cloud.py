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
        self.assertEqual(config.count("client_max_body_size 32m;"), 1)
        self.assertEqual(config.count("proxy_request_buffering off;"), 1)
        self.assertIn("client_max_body_size 1m;", config)
        self.assertIn("location ~ ^/api/file/", config)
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

    def test_receive_respects_the_upload_lock(self):
        import fcntl
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        from cloud_receive import receive
        with TemporaryDirectory() as tmp, patch("cloud_receive.ROOT", Path(tmp)):
            folder = Path(tmp) / "releases"
            folder.mkdir()
            with (folder / ".receive-lock").open("a") as lock:
                fcntl.flock(lock, fcntl.LOCK_EX)
                with self.assertRaises(BlockingIOError):
                    receive({})

    def test_refuse_migration_retries_for_inconsistent_databases(self):
        from cloud_apps import needs_migration
        expected = ["001", "002"]
        self.assertTrue(needs_migration([], expected, False))
        self.assertFalse(needs_migration(["001", "002"], expected, True))
        for history, seeded in [(["001"], True), (["003"], False), (expected, False), ([], True)]:
            with self.assertRaises(ValueError):
                needs_migration(history, expected, seeded)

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
            self.assertEqual({archive.name, ".receive-lock"}, {p.name for p in archive.parent.iterdir()})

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

    def test_staged_files_must_match_signed_release(self):
        import json
        import tarfile
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        from cloud_receive import checksum, verify_staged
        with TemporaryDirectory() as tmp, patch("cloud_receive.run"):
            root = Path(tmp) / ("f" * 40)
            root.mkdir()
            components = {}
            for name in ("iam-admin", "sso", "file-admin"):
                (root / name).mkdir()
                index = root / name / "index.html"
                index.write_text(name)
                bundle = root / (name + ".tar")
                with tarfile.open(bundle, "w") as tar:
                    tar.add(index, "index.html")
                components[name] = checksum(bundle)
            release = root / "release.json"
            release.write_text(json.dumps({"source": root.name, "configs": dict.fromkeys("abcdef"),
                                           "components": components}))
            archive = root / "candidate.tar.gz"
            with tarfile.open(archive, "w:gz") as tar:
                tar.add(release, "release.json")
            (root / "message").write_text(checksum(archive))
            self.assertEqual(root.name, verify_staged(root)["source"])
            for item in (release, index, bundle, archive):
                original = item.read_bytes()
                item.write_bytes(original + b" ")
                with self.assertRaises(ValueError):
                    verify_staged(root)
                item.write_bytes(original)

    def test_firefox_trust_helper_refuses_an_existing_profile(self):
        from firefox_profile import initialize
        from tempfile import TemporaryDirectory
        with TemporaryDirectory() as tmp, self.assertRaises(FileExistsError):
            initialize(Path(tmp), Path(tmp) / "missing.crt")

    def test_managed_command_preserves_unknown_content(self):
        from tempfile import TemporaryDirectory
        from cloud_host import install_command
        with TemporaryDirectory() as tmp:
            path = Path(tmp) / "nexus-ops"
            content = (Path(__file__).resolve().parents[1] / "scripts/restricted.py").read_bytes()
            self.assertNotIn(b"restic", content)
            path.write_bytes(content.replace(b'"docker-compose-v2"]', b'"docker-compose-v2", "restic"]'))
            path.chmod(0o755)
            install_command(path, content)
            self.assertEqual(content, path.read_bytes())
            install_command(path, content)
            path.write_bytes(b"unknown")
            with self.assertRaises(ValueError):
                install_command(path, content)
            self.assertEqual(b"unknown", path.read_bytes())
