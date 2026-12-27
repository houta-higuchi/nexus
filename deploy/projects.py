"""Resolve project delivery through the actual MSBuild references."""
import json
import os
from graphlib import CycleError, TopologicalSorter
from pathlib import Path
from typing import Any
from xml.etree import ElementTree

from inventory.services import SERVICES
from inventory.projects import DEVELOPMENT, VALIDATION, IMAGES, LIBRARIES, MONITORING, PLANNED, SITES, TESTS, VBEN


EXCLUDED = {".git", ".nitro", "node_modules", "bin", "obj", "dist", "__pycache__", ".venv", "venv", ".mypy_cache"}
ENTRY_NAMES = {"package.json", "pyproject.toml", "setup.cfg", "requirements.txt", "Pipfile",
               "Dockerfile", "compose.yaml", "compose.yml", "docker-compose.yml", "docker-compose.yaml",
               "main.ts"}
TASK_EXTENSIONS = (".py", ".command", ".sh", ".bash", ".zsh", ".ps1", ".mjs", ".js", ".cjs", ".mts", ".cts")


def is_entry(path: Path) -> bool:
    if path.name.startswith("Dockerfile.") or path.name in ENTRY_NAMES or path.suffix in TASK_EXTENSIONS + (".csproj", ".fsproj", ".vbproj"):
        return True
    if path.parts[0] == "nodejs" and path.suffix == ".ts":
        return True
    if path.parts[:2] == ("aspnet-core", "observability"):
        return path.suffix in (".xml", ".cfg", ".sql", ".yaml", ".yml")
    return not path.suffix and not path.name.startswith(".") and (
        path.parts[0] == "deploy" or "scripts" in path.parts or "jobs" in path.parts)


class InventoryError(ValueError):
    pass


class DependencyError(InventoryError):
    pass


def discovery(root: Path) -> set[str]:
    def fail(error: OSError) -> None:
        raise error

    found = set()
    for folder, dirs, files in os.walk(root, onerror=fail):
        dirs[:] = [d for d in dirs if d not in EXCLUDED]
        base = Path(folder)
        for name in dirs:
            if (base / name).is_symlink():
                raise InventoryError("工程路径禁止符号链接")
        for name in files:
            path = (base / name).relative_to(root)
            if is_entry(path) or ("." not in name and os.access(base / name, os.X_OK)):
                if (base / name).is_symlink() or not (base / name).is_file():
                    raise InventoryError("工程入口必须是仓库内普通文件")
                found.add(path.as_posix())
    return found


def inventory(root: Path) -> dict[str, Any]:
    projects: dict[str, Any] = {}

    def add(path: str, delivery: str, *services: str) -> None:
        if path in projects:
            raise InventoryError(f"工程重复登记 {path}")
        projects[path] = {"delivery": delivery, "services": list(services)}

    for site, host in SITES.items():
        add(f"apps/{site}/package.json", "static", host)
        if site != "sso":
            for package in VBEN:
                path = f"apps/{site}/vendor/vben/{package}/package.json"
                if package == "apps/backend-mock":
                    add(path, "development")
                else:
                    add(path, "build" if package.startswith("internal/") else "bundled", host)

    for path in TESTS:
        add(path, "test")
    add("aspnet-core/framework/test/Nexus.Sample.IntegrationTests/Nexus.Sample.IntegrationTests.csproj", "example")
    for path in LIBRARIES:
        add(path, "bundled")
    for image, services in IMAGES.items():
        area = "gateways" if image == "Nexus.WebGateway" else "services"
        if any(name not in SERVICES for name in services):
            raise InventoryError(f"{image} 关联未知服务")
        modes = {SERVICES[name].mode for name in services}
        if len(modes) != 1:
            raise InventoryError(f"{image} 实例缺失或运行模式不一致")
        delivery = "job" if "on-demand" in modes else "image"
        add(f"aspnet-core/{area}/src/{image}/{image}.csproj", delivery, *services)

    for service, files in MONITORING.items():
        for name in files:
            add("aspnet-core/observability/" + name, "infrastructure", service)

    agents = sorted(name for name, spec in SERVICES.items()
                    if spec.role == "application" and spec.mode == "resident")
    add("aspnet-core/observability/client.cfg", "infrastructure", *agents)
    for path in VALIDATION:
        add(path, "test")
    for path in DEVELOPMENT:
        add(path, "development")
    for path in ("nexus", "open-private.command", "__main__.py", "impact.py", "ci.py", "preflight.py", "domain_precheck.py", "domain_entry.py", "domain_renew.py", "bootstrap.py", "cloud.py", "cloud_host.py", "cloud_data.py", "cloud_config.py", "private_site.py", "cloud_apps.py", "staging.py", "staging_pull.py", "staging_setup.py", "staging_gate.py", "cloud_monitor.py", "cloud_receive.py", "cloud_release.py", "firefox_profile.py", "scripts/restricted.py", "scripts/build-private.sh", "packages.py", "artifacts.py", "pack.py", "configuration.py", "projects.py", "inventory/__init__.py", "inventory/projects.py", "inventory/services.py", "topology.py"):
        add("deploy/" + path, "tool")
    for path in ("test_inventory.py", "test_plan.py", "test_impact.py", "test_ci.py", "test_preflight.py", "test_domain_precheck.py", "domain_entry_integration.py", "domain_renew_integration.py", "domain_release_integration.py", "domain_browser.cjs", "domain_sso.py", "domain_sso.cjs", "domain_audit.test.cjs", "domain_file.py", "domain_file.cjs", "domain_recovery.py", "domain_recovery.cjs", "domain_recovery_integration.py", "test_cloud.py", "test_staging_pull.py", "private_browser.cjs", "test_packages.py", "ssh_pair.py", "worker_linux.py", "test_artifacts.py", "test_pack.py", "test_config.py", "Dockerfile.preflight"):
        add("deploy/tests/" + path, "test")
    for site, host in SITES.items():
        add(f"apps/{site}/src/main.ts", "bundled", host)
        if site != "sso":
            add(f"apps/{site}/vendor/vben/internal/node-utils/scripts/build.mjs", "build", host)

    found = discovery(root)
    if found - projects.keys():
        raise InventoryError("未登记工程或任务 " + ", ".join(sorted(found - projects.keys())))
    if projects.keys() - found:
        raise InventoryError("已登记入口缺失 " + ", ".join(sorted(projects.keys() - found)))

    for site in SITES:
        package = json.loads((root / "apps" / site / "package.json").read_text(encoding="utf-8"))
        if (not isinstance(package, dict) or package.get("name") != "@nexus/" + site
                or not isinstance(package.get("scripts"), dict) or not package["scripts"].get("build")):
            raise InventoryError(f"{site} 缺少站点构建入口")

    references: dict[str, list[str]] = {}
    for path in sorted(p for p in projects if p.endswith(".csproj")):
        project = ElementTree.parse(root / path)
        output = project.findtext(".//OutputType")
        if output is None:
            executable = project.getroot().get("Sdk") in ("Microsoft.NET.Sdk.Web", "Microsoft.NET.Sdk.Worker")
        else:
            executable = output.strip().lower() in ("exe", "winexe")
        delivery = projects[path]["delivery"]
        if delivery not in ("test", "example") and executable != (delivery in ("image", "job")):
            raise InventoryError(f"可执行工程与交付方式不符 {path}")
        references[path] = []
        for ref in project.iter("ProjectReference"):
            target = ref.get("Include", "").replace("\\", "/")
            relative = os.path.normpath(Path(path).parent / target)
            matches = [relative] if relative in projects and relative.endswith(".csproj") else []
            if "*" in relative:
                matches = [p for p in projects if p.endswith(".csproj")
                           and relative.count("/") == p.count("/") and Path(p).match(relative)]
            if not matches:
                raise DependencyError(f"未知或越界工程引用 {path}")
            references[path].extend(matches)

    try:
        order = list(TopologicalSorter(references).static_order())
    except CycleError:
        raise DependencyError("工程引用存在环") from None

    for path in reversed(order):
        services = projects[path]["services"]
        if path in LIBRARIES and not services:
            raise DependencyError(f"库没有可追溯的宿主 {path}")
        for dependency in references[path]:
            item = projects[dependency]
            if services and item["delivery"] != "bundled":
                raise InventoryError(f"宿主不能随附非库工程 {dependency}")
            item["services"] = sorted(set(services).union(item["services"]))

    return {"projects": projects, "planned": PLANNED}
