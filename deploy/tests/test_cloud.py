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

    def test_release_mode_requires_consistent_issuer_and_gateway_homes(self):
        from cloud_apps import PROJECT, access_mode
        for suffix, expected in [("localhost:18443", "private"), ("nekopang.site", "domain")]:
            issuer = f"https://sso.{suffix}/"
            services = {name: {"environment": {"Issuer": issuer}} for name in PROJECT}
            services["iam-gateway"]["environment"]["IAM__Home"] = f"https://iam.{suffix}/"
            services["file-gateway"]["environment"]["File__Home"] = f"https://file.{suffix}/"
            services["edge"] = {}
            self.assertEqual(expected, access_mode(services))
            for service in services.values():
                for key in service.get("environment", {}):
                    with self.subTest(field=key), self.assertRaises(ValueError):
                        value = service["environment"][key]
                        service["environment"][key] = "https://old.invalid/"
                        try:
                            access_mode(services)
                        finally:
                            service["environment"][key] = value

    def test_running_site_must_use_target_image_and_readonly_release(self):
        from cloud_apps import check_container
        release = Path("/opt/nexus/releases") / ("a" * 40)
        name = "nexus/nexus.webgateway:" + release.name
        config = dict(Image=name, Env=["Issuer=https://sso.nekopang.site/", "IAM__Home=https://iam.nekopang.site/"])
        mount = dict(Destination="/www", Source=str(release / "iam-admin"), RW=False)
        actual = dict(Image="current-image", Config=config, Mounts=[mount])
        check_container("iam-gateway", actual, release, name, "current-image", "domain")
        for change in (dict(Image="old-image"), dict(Config=dict(config, Image=name[:-1] + "b")),
                       dict(Config=dict(config, Env=["Issuer=https://sso.localhost:18443/"])),
                       dict(Mounts=[dict(mount, RW=True)]), dict(Mounts=[dict(mount, Source="/old/iam-admin")])):
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_container("iam-gateway", {**actual, **change}, release, name, "current-image", "domain")

    def test_staging_header_restricts_command_and_transfer(self):
        from staging import parse_header
        row = b"f"*40 + b" 512 " + b"a"*64 + b" " + b"A"*86 + b"==\n"
        self.assertEqual(512, parse_header(row)[1])
        for value in [row[:-1], row.replace(b"512", b"0"), row.replace(b"512", b"9999999999"),
                      b"deploy " + row, row + b"extra", row.replace(b"fff", b"../")]:
            with self.assertRaises(ValueError):
                parse_header(value)

    def test_staging_updates_images_static_mounts_and_gateway_pair(self):
        from staging import proposed
        from cloud_apps import PROJECT
        from cloud_host import ROOT
        import json
        original = {name: {"image": "old", "environment": {}, "volumes": ["/secrets:/config:ro"]}
                    for name in PROJECT}
        original["edge"] = {"image": "pinned"}
        original["iam-gateway"]["volumes"].append(str(ROOT / "releases" / ("b"*40) / "iam-admin") + ":/www:ro")
        original["auth-server"]["volumes"].append(str(ROOT / "releases" / ("b"*40) / "sso") + ":/www:ro")
        original["file-gateway"]["volumes"].append(str(ROOT / "releases" / ("b"*40) / "file-admin") + ":/www:ro")
        release = ROOT / "releases" / ("f"*40)
        images = {project: "new" for project in PROJECT.values()}
        def updated():
            raw = json.dumps({"services": original}).encode()
            return json.loads(proposed(raw, release, images))["services"]
        after = updated()
        self.assertEqual(original["edge"], after["edge"])
        self.assertEqual(["/secrets:/config:ro", str(release / "iam-admin") + ":/www:ro"],
                         after["iam-gateway"]["volumes"])
        self.assertEqual("new", after["file-worker"]["image"])
        original["auth-server"]["volumes"].pop()
        with self.assertRaises(ValueError):
            updated()

    def test_gateway_provisioning_preserves_pair_and_rejects_drift(self):
        from staging import gateway_credentials
        import hashlib
        services = {"iam-gateway": {"environment": {}}, "iam-api": {"environment": {}}}
        gateway = services["iam-gateway"]["environment"]
        api = services["iam-api"]["environment"]
        with self.assertRaises(ValueError):
            gateway_credentials(services, provision=False)
        gateway_credentials(services, provision=True)
        token = gateway["IAM__GatewayCredential"]
        self.assertEqual(len(token), 64)
        self.assertEqual(api["Authorization__Gateway__Sha256"], hashlib.sha256(token.encode()).hexdigest())
        gateway_credentials(services, provision=True)
        self.assertEqual(gateway["IAM__GatewayCredential"], token)
        api["Authorization__Gateway__Sha256"] = "0" * 64
        with self.assertRaises(ValueError):
            gateway_credentials(services, provision=True)
        api.clear()
        with self.assertRaises(ValueError):
            gateway_credentials(services, provision=True)

    def test_only_ordered_extensions_of_the_signed_active_history_can_migrate(self):
        from unittest.mock import patch
        from staging import upgrade_plan
        old = ["20261226010000_First"]
        new = old + ["20261226020000_Next"]
        installed = {"migrations": {"iam": old, "file": old}}
        request = {"migrations": {"iam": new, "file": old}}
        with patch("staging.migration_history", return_value=old):
            self.assertEqual(upgrade_plan(request, installed), ["iam"])
            self.assertEqual(upgrade_plan(installed, installed), [])
            for invalid in ([], list(reversed(new)), old + old, new[1:]):
                with self.assertRaises(ValueError):
                    upgrade_plan({"migrations": {"iam": invalid, "file": old}}, installed)
        with patch("staging.migration_history", return_value=new), self.assertRaises(ValueError):
            upgrade_plan(request, installed)

    def test_migration_review_is_required_for_the_exact_release_pair(self):
        import json
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        from staging import require_migration_review
        with TemporaryDirectory() as tmp, patch("staging.ROOT", Path(tmp)):
            path = Path(tmp) / "state/migration-review.json"
            path.parent.mkdir()
            with self.assertRaises(FileNotFoundError):
                require_migration_review("old", "new")
            review = {"from": "old", "to": "new", "decision": "compatible", "evidence": "review-1"}
            path.write_text(json.dumps(review))
            path.chmod(0o600)
            require_migration_review("old", "new")
            review["decision"] = "forward-only"
            path.write_text(json.dumps(review))
            require_migration_review("old", "new")
            for change in ({"from": "other"}, {"to": "other"}, {"decision": "unsafe"}, {"evidence": " "}):
                path.write_text(json.dumps(review | change))
                with self.assertRaises(ValueError):
                    require_migration_review("old", "new")

    def test_schema_upgrade_only_uses_the_migration_connection(self):
        from unittest.mock import patch
        from cloud_apps import migrate
        def capture(*args):
            path = Path(args[args.index("--env-file") + 1])
            self.assertEqual({line.split("=")[0] for line in path.read_text().splitlines()},
                             {"ConnectionStrings__Default", "SSL_CERT_FILE", "DOTNET_PROCESSOR_COUNT"})
            self.assertEqual(args[-2:], ("verified-image", "iam-schema"))
        with patch("cloud_apps.gateway", return_value="127.0.0.1"), \
                patch("cloud_apps.connection", return_value="isolated") as connection, \
                patch("cloud_apps.run", side_effect=capture):
            migrate("iam", "verified-image", upgrade=True)
            connection.assert_called_once_with("iam", "migrate")

    def test_staging_upgrade_stops_writes_and_preserves_maintenance_after_partial_commit(self):
        from unittest.mock import patch, call
        from tempfile import TemporaryDirectory
        import staging
        source = "b" * 40
        for phase in ("success", "drain", "busy", "file", "activation"):
            with self.subTest(phase=phase), TemporaryDirectory() as tmp:
                root = Path(tmp)
                (root / "state").mkdir()
                (root / "first").write_text("a" * 40)
                (root / "apps").write_bytes(b"original")
                with patch.multiple(staging, ROOT=root, ACTIVE=root/"active", FIRST=root/"first",
                                    APPS=root/"apps", PREVIOUS=root/"pending", UPGRADE=root/"upgrade"), \
                        patch("staging.compose", return_value=b"") as compose, \
                        patch("staging.drain_file_tasks", side_effect=ValueError if phase == "drain" else None), \
                        patch("staging.query", return_value=["f" if phase == "busy" else "t"]), \
                        patch("staging.confirm_revision"), patch("staging.pending", return_value=False), \
                        patch("staging.migrate", side_effect=[None, ValueError if phase == "file" else None]) as migrate, \
                        patch("staging.apply", side_effect=ValueError if phase == "activation" else None) as apply:
                    if phase == "success":
                        staging.upgrade(source, b"new", {}, ["iam", "file"], "image")
                        self.assertEqual(staging.current(), source)
                        self.assertFalse(staging.UPGRADE.exists())
                        apply.assert_called_once_with(source, b"new")
                    else:
                        with self.assertRaises(ValueError):
                            staging.upgrade(source, b"new", {}, ["iam", "file"], "image")
                        self.assertEqual(staging.current(), "a" * 40)
                    if phase in ("drain", "busy"):
                        migrate.assert_not_called()
                        apply.assert_called_once_with("a" * 40, b"original")
                    else:
                        self.assertEqual(migrate.call_args_list, [call("iam", "image", upgrade=True),
                                                                 call("file", "image", upgrade=True)])
                        self.assertEqual(compose.call_args_list[:2], [call(staging.APPS, "stop", "-t", "60", "edge"),
                                                                     call(staging.APPS, "stop", "-t", "60")])
                    if phase in ("file", "activation"):
                        self.assertEqual(staging.UPGRADE.read_text(), source)
                        staging.recover()
                        self.assertNotIn(call("a" * 40, b"original"), apply.call_args_list)
                    self.assertFalse(staging.PREVIOUS.exists())

    def test_gate_rejects_other_commands_and_sources(self):
        from staging_gate import allowed
        for op in ("status", "publish"):
            self.assertTrue(allowed(op, "192.0.2.9", ["192.0.2.0/24"]))
            self.assertFalse(allowed(op, "192.0.3.9", ["192.0.2.0/24"]))
        for op in ("", "id", "publish x", "status;id"):
            self.assertFalse(allowed(op, "192.0.2.9", ["192.0.2.0/24"]))

    def test_failed_activation_restores_previous_application_config(self):
        from unittest.mock import patch
        from tempfile import TemporaryDirectory
        import staging
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "state").mkdir()
            (root / "first").write_text("a"*40)
            (root / "apps").write_bytes(b"original")
            with patch.multiple(staging, ROOT=root, ACTIVE=root/"active", FIRST=root/"first",
                                APPS=root/"apps", PREVIOUS=root/"pending"), \
                    patch("staging.apply", side_effect=[ValueError(), None]) as apply:
                with self.assertRaises(ValueError):
                    staging.switch("b"*40, b"candidate")
                self.assertEqual("a"*40, staging.current())
                self.assertFalse((root/"pending").exists())
                apply.assert_called_with("a"*40, b"original")

    def test_docker_import_requires_exact_tags_configs_and_layers(self):
        from cloud_receive import validate_manifest
        from cloud_apps import PROJECT
        import copy
        source = "f"*40
        configs = {name: "sha256:" + str(i)*64
                   for i, name in enumerate(sorted(set(PROJECT.values()) | {"Nexus.DbMigrator"}), 1)}
        release = {"source": source, "configs": configs}
        manifest = [{"Config": digest[7:], "RepoTags": ["nexus/"+name.lower()+":"+source],
                     "Layers": ["a"*64]} for name, digest in configs.items()]
        names = {"a"*64} | {v[7:] for v in configs.values()}
        validate_manifest(manifest, release, names)
        for row in ({"Config": "e"*64}, {"RepoTags": ["nexus/a:old"]},
                    {"RepoTags": manifest[1]["RepoTags"]}, {"Layers": ["../escape"]}):
            bad = copy.deepcopy(manifest)
            bad[0].update(row)
            with self.assertRaises(ValueError):
                validate_manifest(bad, release, names)
        with self.assertRaises(ValueError):
            validate_manifest(manifest + [manifest[0]], release, names)

    def test_only_docs_can_overtake_a_verified_code_release(self):
        from staging import docs_only
        comparison = {"status": "ahead", "files": [{"filename": "new.md"}]}
        self.assertTrue(docs_only(comparison))
        for row in [{"filename": "old.py"}, {"filename": "new.md", "previous_filename": "old.py"}]:
            self.assertFalse(docs_only({**comparison, "files": [row]}))
        self.assertFalse(docs_only({**comparison, "status": "diverged"}))
        self.assertFalse(docs_only({**comparison, "files": comparison["files"] * 300}))
