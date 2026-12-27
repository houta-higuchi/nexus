import json
import subprocess
import sys
from pathlib import Path
from typing import Any
from xml.etree.ElementTree import ParseError

from preflight import access_table, preflight
from impact import analyze, impact_projects
from projects import InventoryError, inventory
from topology import installation, read_environment, unique_fields

root = Path(__file__).resolve().parent.parent


def run(args: list[str]) -> dict[str, Any]:
    if len(args) == 2 and args[0] == "build-private":
        subprocess.run(["sh", root / "deploy/scripts/build-private.sh", args[1]], check=True, stdout=sys.stderr)
        return {"ok": True, "action": "build-private"}
    if args == ["private-browser"]:
        from private_site import browser
        browser()
        return {"closed": True}
    if args == ["private-site"]:
        from private_site import serve
        serve()
        return {"closed": True}
    if len(args) == 2 and args[0] == "send-private":
        from cloud_release import send
        return send(Path(args[1]))
    if len(args) == 2 and args[0] == "cloud":
        from cloud import execute
        return execute(args[1])
    if len(args) == 2 and args[0] == "package":
        from pack import package
        return package(Path(args[1]).absolute(), inventory(root)["projects"])
    if args[:1] == ["base-packages"] and len(args) == 2 and args[1] in ("--prepare", "--apply"):
        from bootstrap import install_base
        targets = access_table(root / "docs/platform/cicd/ssh-access.local.md")
        return install_base(targets, installation(read_environment(root)), args[1] == "--apply")
    if args in (["check-access"], ["preflight", "--access-table"]):
        targets = access_table(root / "docs/platform/cicd/ssh-access.local.md")
        if args == ["check-access"]:
            return {"localFormat": "ok", "nodes": sorted(targets), "connected": False}
        return preflight(targets, installation(read_environment(root)))
    if args == ["domain-precheck"]:
        from domain_precheck import precheck
        snapshot = json.load(sys.stdin, object_pairs_hook=unique_fields)
        return precheck(snapshot, installation(read_environment(root)))
    if args == ["preflight"]:
        targets = json.load(sys.stdin, object_pairs_hook=unique_fields)
        return preflight(targets, installation(read_environment(root)))
    if args == ["plan"]:
        return {**inventory(root), **installation(read_environment(root))}
    if args[:1] == ["impact"] and len(args) in (2, 3):
        event = args[1]
        arg = args[2] if len(args) == 3 else ""
        state = None
        if event == "deploy":
            state = json.load(sys.stdin, object_pairs_hook=unique_fields)
            if not isinstance(state, dict):
                raise InventoryError("期望逐组件成功状态")
        elif event not in ("push", "pr") or not arg:
            raise InventoryError("非法操作，需提供比较基线")
        projects = impact_projects(root)
        return analyze(root, projects, event, arg, state, arg if event == "deploy" else "")
    raise InventoryError("非法操作，参见 deploy/README.md")


try:
    plan = run(sys.argv[1:])
except InventoryError as error:
    sys.exit(f"计划校验失败，{error}")
except (OSError, ParseError, ValueError, RecursionError, subprocess.CalledProcessError):
    sys.exit("计划校验失败，请检查工程文件、Git 历史和配置格式")
print(json.dumps(plan, ensure_ascii=False, sort_keys=True, indent=2))
if plan.get("ok") is False:
    sys.exit(1)
