"""Pure local installation plan. No secret resolution or host access."""
import json
from graphlib import CycleError, TopologicalSorter
from pathlib import Path
from typing import Any

from inventory.projects import IMAGES, SITES
from inventory.services import NODES, REQUIRES, SERVICES
from projects import InventoryError


def unique_fields(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
    obj = dict(pairs)
    if len(obj) != len(pairs):
        raise InventoryError("环境配置字段重复")
    return obj


def read_environment(root: Path) -> dict[str, Any]:
    path = root / "deploy/environments/shanghai.json"
    if any(p.is_symlink() for p in (root / "deploy", path.parent, path)) or not path.is_file():
        raise InventoryError("环境配置路径无效")
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique_fields)


def validate_environment(config: dict[str, Any]) -> None:
    if (not isinstance(config, dict) or config.keys() != {"nodes", "services"}
            or not isinstance(config["nodes"], dict) or not isinstance(config["services"], dict)):
        raise InventoryError("环境配置仅接受 nodes 与 services 对象")
    if config["nodes"].keys() != NODES.keys():
        raise InventoryError("上海配置必须包含且仅包含节点 A 和 B")
    for node, refs in config["nodes"].items():
        if refs != {"addressRef": f"cloud-dev/{node}/private-ip",
                    "fingerprintRef": f"cloud-dev/{node}/host-key",
                    "credentialRef": f"cloud-dev/{node}/bootstrap"}:
            raise InventoryError(f"{node} 节点配置仅允许登记的地址、指纹与凭据引用")


def startup_order(services: dict[str, Any]) -> list[str]:
    missing = SERVICES.keys() - services.keys()
    if missing:
        raise InventoryError("缺少服务实例 " + ", ".join(sorted(missing)))
    if services.keys() - SERVICES.keys():
        raise InventoryError("未知服务")
    for name, entry in services.items():
        if not isinstance(entry, dict) or entry.get("credentialRef") != "cloud-dev/" + name:
            raise InventoryError(f"{name} 缺失或非法凭据引用")
        if entry.keys() != {"node", "credentialRef", "ports", "dependsOn"}:
            raise InventoryError(f"{name} 服务配置字段不符")
        if not isinstance(entry["node"], str) or entry["node"] not in NODES:
            raise InventoryError(f"{name} 未知节点")
    if services["file-api"]["node"] != services["file-worker"]["node"]:
        raise InventoryError("File 本地卷要求 API 与 Worker 同机")

    bound: dict[tuple[str, int], str] = {}
    graph = {}
    for name, spec in SERVICES.items():
        entry = services[name]
        node = entry["node"]
        if spec.role not in NODES[node]["roles"]:
            raise InventoryError(f"{name} 节点角色不匹配")
        ports = entry["ports"]
        if not isinstance(ports, list) or bool(ports) != (spec.bind != "internal"):
            raise InventoryError(f"{name} 端口与访问范围不符")
        for port in ports:
            if type(port) is not int or not 1 <= port <= 65535:
                raise InventoryError(f"{name} 非法端口")
            if (node, port) in bound:
                raise InventoryError(f"{node} 端口冲突 {port} {bound[node, port]} 与 {name}")
            bound[node, port] = name
        deps = entry["dependsOn"]
        if not isinstance(deps, list) or any(not isinstance(d, str) or d not in SERVICES for d in deps):
            raise InventoryError(f"{name} 依赖未知服务")
        if len(set(deps)) != len(deps):
            raise InventoryError(f"{name} 服务依赖重复")
        graph[name] = deps
    try:
        order = list(TopologicalSorter(graph).static_order())
    except CycleError as error:
        raise InventoryError("服务依赖环 " + " → ".join(error.args[1])) from None
    for name, deps in graph.items():
        if any(services[d]["node"] > services[name]["node"] for d in deps):
            raise InventoryError(f"{name} 依赖违反 A 先于 B 的节点顺序")
    for name, required in REQUIRES.items():
        absent = required.difference(graph[name])
        if absent:
            raise InventoryError(f"{name} 缺少依赖 " + ", ".join(sorted(absent)))
    if services["nginx"]["ports"] != [443, 8443, 8444]:
        raise InventoryError("nginx 需要按 SSO、IAM、File 登记三个调试端口")
    return sorted(order, key=lambda name: services[name]["node"])


def application_images() -> dict[str, str]:
    images: dict[str, str] = {}
    for image, names in IMAGES.items():
        for name in names:
            if name in images:
                raise InventoryError(f"{name} 重复登记镜像")
            if name not in SERVICES or SERVICES[name].role != "application":
                raise InventoryError("镜像指向未知业务服务")
            images[name] = image
    for name, spec in SERVICES.items():
        if spec.role == "application" and name not in images:
            raise InventoryError(f"{name} 缺少镜像")
    for site in ("iam", "file"):
        gateway = f"{site}-gateway"
        if images.get(gateway) != "Nexus.WebGateway":
            raise InventoryError(f"{gateway} 必须使用 WebGateway 镜像")
        if SITES.get(f"{site}-admin") != gateway:
            raise InventoryError(f"{gateway} 缺少对应站点")
    if SITES.get("sso") != "auth-server" or len(SITES) != 3:
        raise InventoryError("上海三站的站点登记不符")
    return images


def installation(config: dict[str, Any]) -> dict[str, Any]:
    validate_environment(config)
    nodes: dict[str, Any] = {}
    images = application_images()
    sites = {name: site for site, name in SITES.items()}
    order = startup_order(config["services"])
    for node, profile in NODES.items():
        services: dict[str, Any] = {}
        volumes = {"config", "secrets", "certificates", "backups", "state"}
        for name, spec in SERVICES.items():
            entry = config["services"][name]
            if entry["node"] != node:
                continue
            mounts = list(spec.volumes)
            if name in sites:
                mounts.extend(["releases/" + sites[name], "data-protection/" + name])
            volumes.update(mounts)
            project = "business" if spec.role == "application" else spec.role
            service = {**entry, "project": "nexus-" + project, "ready": spec.ready,
                       "mode": spec.mode, "bind": spec.bind,
                       "replicas": 1, "maxConcurrentUpdates": 1, "volumes": mounts}
            if name in images:
                service["image"] = images[name]
                if spec.mode == "resident":
                    service["telemetryAgent"] = "mtls/" + name
                    service["dataId"] = name + ".json"
            if name == "db-migrator":
                service["targets"] = ["nexus_iam", "nexus_file"]
            services[name] = service
        nodes[node] = {**profile, **config["nodes"][node], "diskGB": 60,
                       "services": services, "volumes": sorted(volumes)}

    return {"environment": "cloud-dev", "topology": "shanghai-v1", "nodes": nodes, "order": order}
