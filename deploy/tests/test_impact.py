import subprocess
import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'deploy'))
from impact import analyze
from projects import inventory


class ChangeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.projects = inventory(ROOT)["projects"]

    def git(self, *args):
        return subprocess.check_output(["git", *args], cwd=self.repo, text=True).strip()

    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.repo = Path(temp.name)
        self.git("init", "-q")
        self.git("config", "user.email", "test@example.invalid")
        self.git("config", "user.name", "local")
        self.base = self.change("README.md")

    def change(self, *paths):
        for path in paths:
            target = self.repo / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text("local")
        self.git("add", "-A")
        self.git("commit", "-qm", "fixture")
        return self.git("rev-parse", "HEAD")

    def test_pr_merge_base_and_push_before(self):
        other = self.change("apps/file-admin/src/x.ts")
        self.git("checkout", "-q", "--detach", self.base)
        previous = self.change("apps/iam-admin/src/a.vue")
        self.change("docs/guide.md")
        pr = analyze(self.repo, self.projects, "pr", other)
        self.assertEqual(pr["baselines"], [self.base])
        self.assertEqual(pr["build"], ["iam-admin"])
        self.assertFalse(pr["restart"])
        self.assertEqual(analyze(self.repo, self.projects, "push", previous)["verify"], ["docs"])

    def test_shared_and_site_changes(self):
        self.change("aspnet-core/framework/src/Nexus.Bff/Session.cs")
        result = analyze(self.repo, self.projects, "push", self.base)
        self.assertEqual(result["build"], ["Nexus.WebGateway"])
        self.assertEqual(result["restart"], ["file-gateway", "iam-gateway"])
        self.change("apps/sso/src/login.vue", "aspnet-core/framework/src/Nexus.Domain.Shared/Code.cs")
        result = analyze(self.repo, self.projects, "push", self.base)
        self.assertIn("Nexus.DbMigrator", result["build"])
        self.assertIn("browser", result["verify"])
        self.assertTrue({"sso", "iam-admin", "file-admin"} <= set(result["verify"]))

    def test_component_baselines_survive_partial_failure_skip_and_rollback(self):
        from impact import COMPONENTS
        old = {"source": self.base, "digest": "sha256:" + "a"*64, "available": True}
        state = {key: dict(old) for key in COMPONENTS}
        partial = self.change("apps/file-admin/src/x.vue", "apps/iam-admin/src/x.vue")
        state["iam-admin"]["source"] = partial
        self.change("docs/skip.md")
        self.assertEqual(analyze(self.repo, self.projects, "deploy", deployed=state)["build"], ["file-admin"])
        state["iam-admin"]["source"] = self.base
        with self.assertRaisesRegex(ValueError, "file-admin"):
            analyze(self.repo, self.projects, "deploy", deployed=state, component="iam-admin")
        state["iam-admin"]["available"] = False
        self.assertEqual(set(analyze(self.repo, self.projects, "deploy", deployed=state)["build"]), COMPONENTS)
        self.assertTrue(analyze(self.repo, self.projects, "push", "0"*40)["full"])
        self.assertTrue(analyze(self.repo, {}, "push", partial)["full"])

    def test_rename_covers_both_ends_and_project_deletion_is_blocked(self):
        before = self.change("apps/file-admin/src/x.vue")
        self.git("rm", "-q", "apps/file-admin/src/x.vue")
        self.change("apps/iam-admin/src/x.vue")
        self.assertEqual(analyze(self.repo, self.projects, "push", before)["build"], ["file-admin", "iam-admin"])
        entry = "nodejs/worker/package.json"
        added = self.change(entry)
        with self.assertRaisesRegex(ValueError, "未登记"):
            analyze(self.repo, self.projects, "push", before)
        self.git("rm", "-q", entry)
        self.change("docs/after.md")
        with self.assertRaisesRegex(ValueError, "数据归属"):
            analyze(self.repo, self.projects, "push", added)

    def test_contract_and_build_rules_cannot_be_skipped(self):
        before = self.change("docs/iam/login/openapi.yaml")
        self.assertIn("browser", analyze(self.repo, self.projects, "push", self.base)["verify"])
        self.change("aspnet-core/Directory.Build.props")
        self.assertEqual(len(analyze(self.repo, self.projects, "push", before)["build"]), 6)
