"""只检查 Compose 公开的配置，运行结果由真实集成测试验证。"""
import json
import os
from pathlib import Path
import secrets
import subprocess
import unittest


class Deployment(unittest.TestCase):
    def test_isolated_local_stack(self):
        env = dict(os.environ, SIGNOZ_FILES=str(Path(__file__).resolve().parent),
                   SIGNOZ_DB_PASSWORD=secrets.token_hex(),
                   SIGNOZ_DB_ROOT_PASSWORD=secrets.token_hex(),
                   SIGNOZ_JWT_SECRET=secrets.token_hex())
        config = subprocess.check_output(
            ["docker", "compose", "-f", "compose.yaml", "config", "--format", "json"], env=env, cwd=Path(__file__).resolve().parent)
        services = json.loads(config)["services"]
        self.assertEqual(set(services), {"signoz", "collector", "clickhouse", "keeper", "postgres", "migrate"})
        published = set()
        for name, service in services.items():
            self.assertRegex(service["image"], r"(:v?\d+\.\d+\.\d+|@sha256:[0-9a-f]{64})$")
            for port in service.get("ports", []):
                self.assertEqual(port["host_ip"], "127.0.0.1")
                published.add((name, port["target"]))
        self.assertEqual(published, {("signoz", 8080), ("collector", 4317), ("collector", 4318)})
        core = services["signoz"]["environment"]
        self.assertEqual(core["SIGNOZ_SQLSTORE_PROVIDER"], "postgres")
        self.assertTrue(core["SIGNOZ_SQLSTORE_POSTGRES_DSN"].startswith("postgres://signoz:"))
        self.assertTrue(core["SIGNOZ_SQLSTORE_POSTGRES_DSN"].endswith("@postgres:5432/signoz?sslmode=disable"))

    def test_both_otlp_entrypoints_apply_same_allowlist_before_export(self):
        policies = []
        for filename in ("collector.yaml", "secure.yaml"):
            config = Path(__file__).with_name(filename).read_text()
            self.assertEqual(config.count("filter/templates, transform/allowlist,"), 3)
            policies.append(config[config.index("  filter/templates:"):config.index("  batch:")])
        self.assertEqual(*policies)
