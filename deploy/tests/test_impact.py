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

    def test_isolated_ai_changes_only_require_inventory_checks_for_deployment(self):
        self.change("apps/ai-admin/src/main.ts", "apps/ai-assistant/src/App.vue",
                    "nodejs/services/ai-api/src/main.ts", "nodejs/packages/file-access/test/iam.test.mjs",
                    "nodejs/pnpm-lock.yaml", "fast-api/runner-probe/Dockerfile", "fast-api/page-reader/uv.lock")
        result = analyze(self.repo, self.projects, "pr", self.base)
        self.assertEqual(result["build"], [])
        self.assertEqual(result["restart"], [])
        self.assertEqual(result["verify"], ["deploy"])
        self.change("apps/sso/src/login.vue")
        mixed = analyze(self.repo, self.projects, "push", self.base)
        self.assertEqual(mixed["build"], ["sso"])
        self.assertTrue({"deploy", "browser", "dotnet", "sso"} <= set(mixed["verify"]))
        self.change("nodejs/services/ai-api/src/new-task.ts")
        with self.assertRaisesRegex(ValueError, "未登记.*new-task"):
            analyze(self.repo, self.projects, "push", self.base)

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
        self.assertEqual(["iam-admin"], analyze(self.repo, self.projects, "deploy", deployed=state,
                                                 component="iam-admin")["build"])
        self.change("aspnet-core/framework/src/Nexus.Bff/Contract.cs")
        with self.assertRaisesRegex(ValueError, "Nexus.WebGateway"):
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

    def test_upload_output_contract_covers_clients_and_both_storage_modes(self):
        self.change("aspnet-core/modules/file/src/Nexus.File.Application.Contracts/Uploads/Outputs/UploadSessionDto.cs",
                    "aspnet-core/modules/file/test/Nexus.File.Application.Tests/Uploads/UploadContractTests.cs")
        plan = analyze(self.repo, self.projects, "pr", self.base)
        self.assertIn("Nexus.File.HttpApi.Host", plan["build"])
        self.assertEqual(set(plan["verify"]), {"dotnet", "storage", "browser", "sso", "iam-admin", "file-admin"})
        self.change("aspnet-core/modules/file/src/Nexus.File.Domain/Uploads/Entities/UploadSession.cs")
        checks = set(analyze(self.repo, self.projects, "pr", self.base)["verify"])
        self.assertTrue({"capacity", "storage"} <= checks)
        self.assertNotIn("preview", checks)

    def test_packaging_code_changes_invalidate_previously_built_layers(self):
        from impact import COMPONENTS
        self.change("deploy/pack.py")
        result = analyze(self.repo, self.projects, "push", self.base)
        self.assertEqual(set(result["build"]), COMPONENTS)
        self.assertIn("dotnet", result["verify"])
        self.assertIn("deploy", result["verify"])
        self.assertNotIn("preview", result["verify"])

    def test_deployment_tool_update_does_not_pack_all_images(self):
        self.change("deploy/preflight.py")
        result = analyze(self.repo, self.projects, "push", self.base)
        self.assertEqual(result["build"], [])
        self.assertEqual(result["verify"], ["deploy"])

    def test_admin_login_contracts_verify_all_sites(self):
        for path in ("utils/sso.ts", "api/core/auth.ts", "store/auth.ts"):
            base = self.git("rev-parse", "HEAD")
            self.change("apps/iam-admin/src/" + path)
            result = analyze(self.repo, self.projects, "pr", base)
            self.assertTrue({"sso", "file-admin", "iam-admin", "browser", "dotnet"} <= set(result["verify"]))

    def test_an_older_site_does_not_repeat_an_applied_configuration_restart(self):
        from impact import COMPONENTS
        updated = self.change("deploy/config/file-api.json")
        old = {"source": self.base, "digest": "sha256:" + "b"*64, "available": True}
        state = {key: dict(old) for key in COMPONENTS}
        self.assertEqual(["file-api"], analyze(self.repo, self.projects, "deploy", deployed=state)["restart"])
        state["Nexus.File.HttpApi.Host"]["source"] = updated
        self.assertEqual([], analyze(self.repo, self.projects, "deploy", deployed=state)["restart"])
        state["Nexus.File.HttpApi.Host"]["source"] = self.base
        state["configSources"] = {"file-api": updated}
        self.assertEqual([], analyze(self.repo, self.projects, "deploy", deployed=state)["restart"])
