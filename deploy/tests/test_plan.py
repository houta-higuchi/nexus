import json
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CLI = ROOT / "deploy/nexus"


class PlanTests(unittest.TestCase):
    def test_checkout_inventory(self):
        plan = json.loads(subprocess.check_output([CLI, "plan"]))
        projects = plan["projects"]
        self.assertEqual(
            {path: item["services"] for path, item in projects.items() if item["delivery"] == "static"},
            {"apps/sso/package.json": ["auth-server"],
             "apps/iam-admin/package.json": ["iam-gateway"],
             "apps/file-admin/package.json": ["file-gateway"]})
        images = {Path(p).stem: v["services"] for p, v in projects.items()
                  if v["delivery"] in ("image", "job")}
        self.assertEqual(images, {
            "Nexus.WebGateway": ["file-gateway", "iam-gateway"],
            "Nexus.AuthServer": ["auth-server"],
            "Nexus.Iam.HttpApi.Host": ["iam-api"],
            "Nexus.File.HttpApi.Host": ["file-api"],
            "Nexus.File.Worker": ["file-worker"],
            "Nexus.DbMigrator": ["db-migrator"],
        })
        self.assertEqual(projects["aspnet-core/framework/src/Nexus.Redis/Nexus.Redis.csproj"]["services"],
                         ["file-gateway", "iam-gateway"])
        self.assertEqual(projects["apps/iam-admin/vendor/vben/packages/utils/package.json"]["services"],
                         ["iam-gateway"])
        self.assertEqual(projects["apps/file-admin/vendor/vben/apps/backend-mock/package.json"]["delivery"],
                         "development")
        sample = next(v for p, v in projects.items() if p.endswith("Nexus.Sample.IntegrationTests.csproj"))
        self.assertEqual(sample["delivery"], "example")
        self.assertEqual(projects["aspnet-core/observability/platform.yaml"]["services"], ["signoz"])
        self.assertEqual(set(plan["planned"]), {"edge-gateway"})
        for entry in ("apps/ai-assistant/package.json", "apps/ai-admin/src/main.ts",
                      "nodejs/services/ai-api/src/main.ts", "nodejs/modules/assistant/core/src/index.ts",
                      "fast-api/page-reader/reader.py", "fast-api/runner-probe/Dockerfile.analysis"):
            self.assertEqual(projects[entry], {"delivery": "development", "services": []}, entry)
        for entry in ("apps/ai-assistant/test/chat.test.mjs", "nodejs/scripts/check-deps.mjs",
                      "nodejs/services/ai-api/test/milestone.mjs", "fast-api/page-reader/test_reader.py"):
            self.assertEqual(projects[entry], {"delivery": "test", "services": []}, entry)

    def test_illegal_operations_never_run(self):
        for args in (["deploy"], ["plan", "../../other"], ["plan", "secret-sentinel"]):
            with self.subTest(args=args):
                result = subprocess.run([CLI, *args], capture_output=True, text=True)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("非法操作", result.stderr)
                self.assertNotIn("secret-sentinel", result.stderr)
                self.assertEqual(result.stdout, "")

    def test_shanghai_installation(self):
        plan = json.loads(subprocess.check_output([CLI, "plan"]))
        a, b = plan["nodes"]["A"], plan["nodes"]["B"]
        for node in [a, b]:
            self.assertTrue({"docker-engine", "compose-v2", "host-collector"} <= set(node["software"]))
            self.assertNotIn("backups", node["volumes"])
            self.assertFalse({"restic", "postgresql-client-16"} & set(node["software"]))
        self.assertIn("certbot", b["software"])
        self.assertTrue({"postgres", "redis", "nacos", "signoz-postgres", "keeper", "clickhouse",
                         "signoz-migrate", "signoz", "haproxy", "collector"} <= set(a["services"]))
        self.assertTrue({"data/postgres", "data/derby", "data/clickhouse", "data/keeper",
                         "data/signoz-postgres"} <= set(a["volumes"]))
        self.assertIn("nginx", b["services"])
        self.assertIn("data/file", b["volumes"])
        self.assertEqual(b["services"]["db-migrator"]["mode"], "on-demand")
        self.assertEqual(b["services"]["db-migrator"]["targets"], ["nexus_iam", "nexus_file"])
        self.assertEqual(b["services"]["iam-gateway"]["image"], b["services"]["file-gateway"]["image"])
        self.assertEqual(sum(s["replicas"] for s in b["services"].values()
                             if s["mode"] == "resident" and "image" in s), 6)
        for name, service in {**a["services"], **b["services"]}.items():
            self.assertTrue(service["ready"])
            for dependency in service["dependsOn"]:
                self.assertLess(plan["order"].index(dependency), plan["order"].index(name))


class TopologyTests(unittest.TestCase):
    def setUp(self):
        import sys
        sys.path.insert(0, str(ROOT / "deploy"))
        self.addCleanup(sys.path.pop, 0)
        from topology import installation, read_environment
        self.plan = installation
        self.config = read_environment(ROOT)
        self.services = self.config["services"]

    def test_required_instances_and_known_targets(self):
        for gateway in ["iam-gateway", "file-gateway"]:
            with self.subTest(gateway=gateway):
                removed = self.services.pop(gateway)
                with self.assertRaisesRegex(ValueError, gateway):
                    self.plan(self.config)
                self.services[gateway] = removed
        self.services["file-api"]["node"] = "unknown"
        with self.assertRaisesRegex(ValueError, "未知节点"):
            self.plan(self.config)
        self.services["file-api"]["node"] = "B"
        self.services["unregistered"] = {}
        with self.assertRaisesRegex(ValueError, "未知服务"):
            self.plan(self.config)

    def test_each_gateway_must_have_an_image_and_its_own_site(self):
        from unittest.mock import patch
        from inventory.projects import IMAGES, SITES

        with patch.dict(IMAGES, {"Nexus.WebGateway": ["iam-gateway"]}):
            with self.assertRaisesRegex(ValueError, "file-gateway.*镜像"):
                self.plan(self.config)
        with patch.dict(IMAGES, {"Nexus.File.Worker": ["file-worker", "iam-gateway"]}):
            with self.assertRaisesRegex(ValueError, "iam-gateway.*镜像"):
                self.plan(self.config)
        with patch.dict(SITES, {"file-admin": "iam-gateway"}):
            with self.assertRaisesRegex(ValueError, "站点"):
                self.plan(self.config)

    def test_file_storage_requires_same_host(self):
        self.services["file-worker"]["node"] = "A"
        with self.assertRaisesRegex(ValueError, "本地卷.*同机"):
            self.plan(self.config)

    def test_dependencies_must_resolve_and_be_acyclic(self):
        self.services["redis"]["dependsOn"] = ["unknown"]
        with self.assertRaisesRegex(ValueError, "未知服务"):
            self.plan(self.config)
        self.services["redis"]["dependsOn"] = ["iam-gateway"]
        with self.assertRaisesRegex(ValueError, "依赖环"):
            self.plan(self.config)
        self.services["redis"]["dependsOn"] = ["file-worker"]
        with self.assertRaisesRegex(ValueError, "节点顺序"):
            self.plan(self.config)

    def test_ports_are_unique_per_node(self):
        for ports, error in [([5432], "端口冲突"), ([6379, 6379], "端口冲突"),
                             ([0], "端口"), ([True], "端口"), ([65536], "端口")]:
            with self.subTest(ports=ports):
                self.services["redis"]["ports"] = ports
                with self.assertRaisesRegex(ValueError, error):
                    self.plan(self.config)

    def test_identity_references_are_required_and_config_is_closed(self):
        for entry, field in [(self.services["iam-api"], "credentialRef"),
                             (self.config["nodes"]["A"], "fingerprintRef"),
                             (self.config["nodes"]["B"], "credentialRef")]:
            original = entry.pop(field)
            with self.assertRaisesRegex(ValueError, "引用"):
                self.plan(self.config)
            entry[field] = "secret-sentinel"
            with self.assertRaisesRegex(ValueError, "引用") as error:
                self.plan(self.config)
            self.assertNotIn("secret-sentinel", str(error.exception))
            entry[field] = original
        for key in ["password", "volumes", "command", "replicas"]:
            self.services["file-api"][key] = "../secret-sentinel"
            with self.assertRaisesRegex(ValueError, "配置") as error:
                self.plan(self.config)
            self.assertNotIn("secret-sentinel", str(error.exception))
            del self.services["file-api"][key]

    def test_config_cannot_redirect_or_hide_duplicate_fields(self):
        from tempfile import TemporaryDirectory
        from topology import read_environment
        with TemporaryDirectory() as directory:
            root = Path(directory)
            path = root / "deploy/environments/shanghai.json"
            path.parent.mkdir(parents=True)
            path.write_text('{"nodes": {}, "nodes": {}}')
            with self.assertRaisesRegex(ValueError, "重复"):
                read_environment(root)
            path.unlink()
            path.symlink_to(ROOT / "deploy/environments/shanghai.json")
            with self.assertRaisesRegex(ValueError, "路径"):
                read_environment(root)

    def test_required_dependencies_cannot_disappear(self):
        self.services["file-gateway"]["dependsOn"].remove("file-api")
        with self.assertRaisesRegex(ValueError, "file-gateway.*file-api"):
            self.plan(self.config)

    def test_debug_ports_cannot_silently_disappear(self):
        self.services["nginx"]["ports"] = [443]
        with self.assertRaisesRegex(ValueError, "nginx.*端口"):
            self.plan(self.config)


class LocalOnlyTests(unittest.TestCase):
    def test_repeatable_from_outside_checkout_without_remote_tools(self):
        import os
        import shutil
        from tempfile import TemporaryDirectory
        with TemporaryDirectory() as directory:
            work = Path(directory)
            for tool in ("dirname", "python3"):
                (work / tool).symlink_to(shutil.which(tool))
            for tool in ("ssh", "scp", "docker", "curl", "wget", "rsync"):
                stub = work / tool
                stub.write_text("#!/bin/sh\necho called > invoked\nexit 1\n")
                stub.chmod(0o755)
            environment = {"PATH": directory, "HOME": directory, "SSH_AUTH_SOCK": "secret-sentinel",
                           "POSTGRES_PASSWORD": "secret-sentinel", "PYTHONPATH": directory}
            first = subprocess.check_output([CLI, "plan"], cwd=work, env=environment)
            self.assertEqual(first, subprocess.check_output([CLI, "plan"], cwd=ROOT))
            self.assertNotIn(b"secret-sentinel", first)
            self.assertNotIn(os.fsencode(ROOT), first)
            self.assertFalse((work / "invoked").exists())
