import sys
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy"))
from projects import inventory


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
        import os
        import shutil
        with TemporaryDirectory() as directory:
            root = Path(directory)
            for folder, dirs, files in os.walk(ROOT):
                dirs[:] = [d for d in dirs if d not in {
                    ".git", ".nitro", "node_modules", "dist", "bin", "obj", ".venv", ".mypy_cache"}]
                target = root / Path(folder).relative_to(ROOT)
                for name in files:
                    if name.endswith((".csproj", ".json", ".yaml", ".py", ".sh", ".mjs", ".ts")) or name == "nexus":
                        target.mkdir(parents=True, exist_ok=True)
                        shutil.copyfile(Path(folder) / name, target / name)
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
