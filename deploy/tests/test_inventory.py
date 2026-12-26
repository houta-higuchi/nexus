import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy"))
from projects import discovery, inventory


class InventoryTests(unittest.TestCase):
    def test_unregistered_projects_discovered_without_solution_or_workspace_membership(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            for path in ["apps/fourth/package.json", "nodejs/apps/jobs/package.json",
                         "aspnet-core/tools/New.csproj", "fast-api/ocr/pyproject.toml",
                         "fast-api/jobs/run.py", "ops/backup.sh"]:
                entry = root / path
                entry.parent.mkdir(parents=True, exist_ok=True)
                entry.touch()
            with self.assertRaisesRegex(ValueError, "未登记.*fourth.*New.csproj.*run.py.*pyproject.*nodejs.*backup"):
                inventory(root)

    def test_project_link_cannot_escape(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "package.json").symlink_to(ROOT / "apps/sso/package.json")
            with self.assertRaisesRegex(ValueError, "普通文件"):
                inventory(root)

    def test_project_kind_and_references_are_verified(self):
        import shutil
        with TemporaryDirectory() as directory:
            root = Path(directory)
            for entry in discovery(ROOT):
                target = root / entry
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(ROOT / entry, target)
            library = root / "aspnet-core/framework/src/Nexus.Bff/Nexus.Bff.csproj"
            for xml, reason in [
                ("<Project Sdk='Microsoft.NET.Sdk.Web'/>", "可执行"),
                ("<Project><ProjectReference Include='/tmp/out.csproj'/></Project>", "引用"),
                ("<Project><ProjectReference Include='Nexus.Bff.csproj'/></Project>", "环"),
            ]:
                with self.subTest(reason=reason):
                    library.write_text(xml)
                    with self.assertRaisesRegex(ValueError, reason):
                        inventory(root)

    def test_standalone_tasks_and_monitoring_files_require_registration(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            for path in ["deploy/scripts/backup", "ops/refresh.bash", "nodejs/jobs/merge.mts",
                         "aspnet-core/observability/new.cfg"]:
                entry = root / path
                entry.parent.mkdir(parents=True, exist_ok=True)
                entry.touch()
            with self.assertRaisesRegex(ValueError, "未登记.*new.cfg.*backup.*merge.mts.*refresh.bash"):
                inventory(root)

    def test_monitoring_assets_include_both_nodes_and_cannot_disappear(self):
        projects = inventory(ROOT)["projects"]
        self.assertEqual(projects["aspnet-core/observability/edge.cfg"]["services"], ["haproxy"])
        self.assertEqual(set(projects["aspnet-core/observability/client.cfg"]["services"]),
                         {"iam-gateway", "file-gateway", "auth-server", "iam-api", "file-api", "file-worker"})
        with TemporaryDirectory() as directory:
            root = Path(directory)
            for path in discovery(ROOT) - {"aspnet-core/observability/keeper.xml"}:
                entry = root / path
                entry.parent.mkdir(parents=True, exist_ok=True)
                entry.touch()
            with self.assertRaisesRegex(ValueError, "缺失.*keeper.xml"):
                inventory(root)

    def test_unregistered_variant_of_dockerfile_is_discovered(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "Dockerfile.other").touch()
            with self.assertRaisesRegex(ValueError, "未登记.*Dockerfile.other"):
                inventory(root)
