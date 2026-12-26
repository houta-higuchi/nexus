import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from packages import compare_packages


class PackageTests(unittest.TestCase):
    def test_role_requirements_do_not_cross_nodes(self):
        first = compare_packages("A", {})
        second = compare_packages("B", {})
        self.assertIn("postgresql-client-16", first)
        self.assertNotIn("certbot", first)
        self.assertIn("certbot", second)
        self.assertNotIn("postgresql-client-16", second)
        self.assertEqual("missing", second["restic"]["action"])
        with self.assertRaises(ValueError):
            compare_packages("C", {})

    def test_recheck_reuses_compatible_versions_without_replacing_other_sources(self):
        versions = {"docker-ce": "5:28.0.0-1~ubuntu", "docker-compose-plugin": "2.39.1",
                    "postgresql-client-16": "16.6-0ubuntu1", "restic": "0.16.1-1",
                    "chrony": "4.5-1ubuntu4"}
        plan = compare_packages("A", versions)
        for name in versions:
            self.assertEqual("reuse", plan[name]["action"])
        self.assertNotIn("docker.io", plan)
        self.assertNotIn("systemd-timesyncd", plan)
        del versions["restic"]
        self.assertEqual("missing", compare_packages("A", versions)["restic"]["action"])
        versions.update({"docker.io": "27.5.1", "docker-compose-plugin": "1.8.0",
                         "postgresql-client-16": "15.9"})
        for pkg in ("docker-ce", "docker-compose-plugin", "postgresql-client-16"):
            self.assertEqual("conflict", compare_packages("A", versions)[pkg]["action"])
