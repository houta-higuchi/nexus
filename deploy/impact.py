"""Compare immutable revisions, then map changed inputs to artifacts and runtime instances."""
import re
import subprocess
from collections import defaultdict
from pathlib import Path
from typing import Any, Optional

from inventory.projects import IMAGES, SITES
from inventory.services import SERVICES
from projects import InventoryError, is_entry

COMPONENTS = set(IMAGES) | set(SITES)
ALL_CHECKS = {"docs", "deploy", "dotnet", "browser", "storage", "capacity", "preview", "monitoring", *SITES}


def git(root: Path, *args: str) -> str:
    return subprocess.check_output(["git", "-C", str(root), *args], stderr=subprocess.DEVNULL).decode()


def inputs(path: str, projects: dict[str, Any]) -> tuple[set[str], set[str], set[str]]:
    """Artifact build, validation requirements and configuration-only restarts."""
    if path.lower().endswith((".md", ".excalidraw")):
        return set(), {"docs"}, set()
    parts = Path(path).parts
    if parts[0] == "apps" and len(parts) > 2 and parts[1] in SITES:
        site = parts[1]
        tests = {site}
        if site == "sso" or "login" in path.lower():
            tests.update(["dotnet", "browser", *SITES])
        return ({site} if parts[2] != "tests" else set()), tests, set()
    if path.startswith("aspnet-core/observability/"):
        return set(), {"monitoring", "deploy"}, set()
    if path.startswith("aspnet-core/"):
        tests = {"dotnet"}
        if "test" in parts:
            builds: set[str] = set()
        else:
            owner = next((v for p, v in projects.items()
                          if p.endswith(".csproj") and path.startswith(p.rsplit("/", 1)[0] + "/")), None)
            builds = {image for image, names in IMAGES.items()
                      if owner is None or set(names).intersection(owner["services"])}
        if builds.intersection({"Nexus.AuthServer", "Nexus.WebGateway", "Nexus.Iam.HttpApi.Host"}) or "iam" in parts:
            tests.update(["browser", *SITES])
        if "file" in parts or builds.intersection({"Nexus.File.Worker", "Nexus.File.HttpApi.Host"}):
            tests.update(["storage", "capacity", "preview"])
        if "Observability" in path:
            tests.add("monitoring")
        return builds, tests, set()
    if path.startswith("deploy/config/") and Path(path).stem in SERVICES:
        return set(), {"deploy"}, {Path(path).stem}
    if path.startswith(("deploy/", ".github/")) and Path(path).name != "Dockerfile":
        restart = set()
        if path.startswith(("deploy/environments/", "deploy/compose/", "deploy/inventory/")):
            restart = {s for s, v in SERVICES.items() if v.role in ("application", "edge") and v.mode == "resident"}
        return set(), {"deploy"}, restart
    return COMPONENTS, ALL_CHECKS, set()


def analyze(root: Path, projects: dict[str, Any], event: str, base: str = "",
            deployed: Optional[dict[str, Any]] = None, component: str = "") -> dict[str, Any]:
    if event not in ("pr", "push", "deploy") or (component and component not in COMPONENTS):
        raise InventoryError("未知分析类型或组件")
    head = git(root, "rev-parse", "HEAD").strip()
    baselines: dict[str, set[str]] = defaultdict(set)
    reasons: dict[str, set[str]] = defaultdict(set)
    verify: set[str] = set()
    build: set[str] = set()
    restart: set[str] = set()
    fallback = not projects
    for name in COMPONENTS:
        source = base
        if event == "deploy":
            entry = (deployed or {}).get(name, {})
            if (not isinstance(entry, dict) or entry.get("available") is not True or
                    not re.fullmatch(r"sha256:[a-f0-9]{64}", str(entry.get("digest", "")))):
                fallback = True
                continue
            source = entry.get("source", "")
        if not isinstance(source, str) or not re.fullmatch("[a-f0-9]{40}", source):
            fallback = True
            continue
        baselines[source].add(name)
    if event == "pr" and baselines:
        try:
            common = git(root, "merge-base", head, base).strip()
            baselines = {common: COMPONENTS}
        except subprocess.CalledProcessError:
            fallback = True
            baselines = {}
    for source, group in sorted(baselines.items()):
        try:
            diff = git(root, "diff", "--no-ext-diff", "--no-renames", "--name-status",
                       "-z", source, head, "--").split("\0")
        except subprocess.CalledProcessError:
            fallback = True
            continue
        for status, path in zip(diff[::2], diff[1::2]):
            if status == "D" and is_entry(Path(path)):
                raise InventoryError(f"删除或改名须核对原部署与数据归属 {path}")
            if status == "A" and is_entry(Path(path)) and path not in projects and projects:
                raise InventoryError(f"未登记工程 {path}")
            artifacts, tests, reloads = inputs(path, projects)
            selected = group.intersection(artifacts)
            if artifacts and not selected:
                continue
            verify.update(tests)
            build.update(selected)
            restart.update(reloads)
            for key in selected | tests | reloads:
                reasons[key].add(path)
    if fallback:
        build = set(COMPONENTS)
        verify = set(ALL_CHECKS)
        for key in build | verify:
            reasons[key].add("基线、制品或依赖图不可用")
    for image in build.intersection(IMAGES):
        for service in IMAGES[image]:
            if SERVICES[service].mode == "resident":
                restart.add(service)
                reasons[service].update(reasons[image])
    if component and build - {component}:
        raise InventoryError("无法单独发布，需共同更新 " + ", ".join(sorted(build - {component})))
    return {"source": head, "baselines": sorted(baselines), "full": fallback,
            "build": sorted(build), "restart": sorted(restart), "verify": sorted(verify),
            "reasons": {k: sorted(v) for k, v in reasons.items()}}
