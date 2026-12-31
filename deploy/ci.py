"""Execute a verification plan in a clean CI checkout. Keep credentials out of reports."""
import hashlib
import json
import os
import posixpath
import re
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
from typing import Any
from xml.etree import ElementTree

from impact import ALL_CHECKS, analyze, git, impact_projects
from inventory.projects import SITES
from projects import InventoryError

ROOT = Path(__file__).resolve().parent.parent
BACKEND = ROOT / "aspnet-core"
FILE = "modules/file/test/Nexus.File.IntegrationTests"


def budget(minutes: str, public_standard: bool = False) -> None:
    if public_standard and not minutes:
        return
    if not minutes.isdecimal() or int(minutes) <= 0:
        raise InventoryError("可用 CI 分钟不足或未确认，暂停验证")


def failure_location(row: ElementTree.Element) -> dict[str, str]:
    name = row.get("testName", "").partition("(")[0]
    message = row.findtext(".//{*}ErrorInfo/{*}Message") or ""
    stack = row.findtext(".//{*}ErrorInfo/{*}StackTrace") or ""
    error = re.match(r"\s*([\w.]+Exception|Assert\.\w+\(\))(?=\s|:|$)", message)
    line = re.search(r"[/\\]([\w.]+Tests\.cs):line (\d+)", stack)
    failure = {
        "test": name if re.fullmatch(r"Nexus\.[\w.]+", name) else "unknown",
        "error": error[1] if error else "unknown",
        "location": f"{line[1]}:{line[2]}" if line else "unknown",
    }
    if failure["error"] == "System.IO.IOException" and re.search(
            r"(?m)^\s*-{2,}>?\s*Microsoft\.AspNetCore\.Connections\.AddressInUseException(?=\s|:|$)", message):
        failure["cause"] = "AddressAlreadyInUse"
    return failure


def monitoring_failures(log: str) -> list[dict[str, str]]:
    """Read unittest summaries without copying messages, commands or arbitrary identifiers."""
    failures = []
    for block in re.split(r"(?m)^={20,}$", log):
        case = re.search(r"(?m)^(?:FAIL|ERROR): (test_\w+) \((test_\w+)\.\w+(?:\.\1)?\)$", block)
        if not case:
            continue
        source = BACKEND / "observability" / (case[2] + ".py")
        if not source.is_file() or f"def {case[1]}(" not in source.read_text():
            continue
        lines = re.findall(r'(?m)^  File "[^"\n]*/observability/' + re.escape(source.name) + r'", line (\d+)', block)
        errors = re.findall(
            r"(?m)^(?:urllib\.error\.|subprocess\.|json\.decoder\.)?"
            r"(AssertionError|TimeoutError|HTTPError|URLError|CalledProcessError|TimeoutExpired|"
            r"FileNotFoundError|PermissionError|ConnectionError|RuntimeError|ValueError|KeyError|"
            r"IndexError|TypeError|JSONDecodeError)(?=:|$)", block)
        failure = {"test": case[1], "error": errors[-1] if errors else "unknown",
                   "location": f"{source.name}:{lines[-1]}" if lines else "unknown"}
        statuses = re.findall(r"(?m)^urllib\.error\.HTTPError: HTTP Error ([45][0-9]{2})\b", block)
        if failure["error"] == "HTTPError" and statuses:
            failure["status"] = statuses[-1]
        if failure["error"] == "CalledProcessError":
            replay = re.search(r'(?m)^  File "[^"\n]*/observability/test_(iam|agent)\.py", line \d+, in replay$', block)
            if replay:
                failure["replay"] = "IAM" if replay[1] == "iam" else "Agent"
            if case[1] == "test_switch" and len(lines) > 1:
                failure["caller"] = f"{source.name}:{lines[0]}"
        failures.append(failure)
    return failures


def verify_results(folder: Path, required: list[str]) -> dict[str, Any]:
    rows = []
    browser_errors = set()
    for path in folder.glob("*.trx"):
        test_run = ElementTree.parse(path)
        rows.extend(test_run.findall(".//{*}UnitTestResult"))
        output = test_run.findtext(".//{*}ResultSummary/{*}Output/{*}StdOut") or ""
        browser_errors.update(re.findall(
            r"^browser-check=((?:issuer|iam|file|desk)/(?:document|script|fetch)/(?:ERR_[A-Z0-9_]{1,60}|[45][0-9]{2}))$",
            output, re.MULTILINE))
    tests = [r.get("testName", "") for r in rows if r.get("outcome") == "Passed"]
    missing = [key for key in required if not any(key in name.partition("(")[0].split(".") for name in tests)]
    skipped = [failure_location(r)["test"] for r in rows if r.get("outcome") == "NotExecuted"]
    return {"ok": bool(rows) and len(rows) == len(tests) and not missing,
            "expected": required, "actual": len(rows), "passed": len(tests),
            "browserErrors": sorted(browser_errors) if len(tests) != len(rows) else [],
            "failures": [failure_location(r) for r in rows if r.get("outcome") == "Failed"],
            "skipped": len(skipped), "skippedTests": skipped, "missing": missing,
            "skipReason": "TRX NotExecuted" if skipped else ""}


# Only these historical records refer to the pre-GitHub paths. Keep the
# original Markdown and verify the replacement in the checked-out revision.
PLATFORM = "docs/platform/cicd"
HISTORICAL_SPECS = {
    "docs/file/upload/changes/0021-cos-spec.md": "file-cos",
    f"{PLATFORM}/changes/0004-spec.md": "platform-cicd",
    f"{PLATFORM}/changes/0005-repository-bootstrap.md": "platform-cicd",
    f"{PLATFORM}/changes/0030-domain-spec.md": "platform-domain",
}
SPEC_PATHS = {
    "file-cos": "docs/file/upload/cos-spec.md",
    "platform-cicd": f"{PLATFORM}/spec.md",
    "platform-domain": f"{PLATFORM}/domain-spec.md",
}
DOMAIN_ISSUES = {"25-domain.md": 279, "26-public.md": 280}


def migrated_link(entry: str, target: str, current: set[str]) -> bool:
    feature = HISTORICAL_SPECS.get(entry)
    if feature and target == f".scratch/{feature}/spec.md":
        return SPEC_PATHS[feature] in current
    if entry != f"{PLATFORM}/changes/0030-domain-spec.md":
        return False
    prefix = ".scratch/platform-cicd/issues/"
    if not target.startswith(prefix):
        return False
    issue = DOMAIN_ISSUES.get(target[len(prefix):])
    tasks = f"{PLATFORM}/tasks.md"
    if not issue or tasks not in current:
        return False
    url = f"https://github.com/houta-higuchi/nexus/issues/{issue}"
    return f"]({url})" in (ROOT / tasks).read_text(encoding="utf-8")


def check_docs(source: str, base: str = "") -> None:
    def tree(revision: str) -> set[str]:
        return set(git(ROOT, "ls-tree", "-rt", "--name-only", "-z", revision).split("\0"))

    current = tree(source)
    previous = tree(base) if base else set()
    changed = (set(git(ROOT, "diff", "--name-only", "-z", base, source).split("\0"))
               if base else current)
    for entry in sorted(current):
        if not entry.endswith(".md"):
            continue
        parts = Path(entry).parts
        if (entry not in previous and len(parts) == 3 and parts[0] == "docs"
                and parts[-1] in {"requirements.md", "design.md", "domain-model.md", "tasks.md"}):
            raise InventoryError("功能文档缺少功能目录 " + entry)
        doc = ROOT / entry
        if doc.is_symlink():
            raise InventoryError("文档不能是符号链接 " + entry)
        for link in re.findall(r"\]\(([^\s)]+)\)", doc.read_text(encoding="utf-8")):
            href = link.split("#")[0]
            if not href or ":" in href or href.startswith("/") or "{" in href:
                continue
            target = posixpath.normpath(posixpath.join(posixpath.dirname(entry), href))
            if target == "." or target in current or (entry not in changed and target not in previous):
                continue
            if migrated_link(entry, target, current):
                continue
            # Immutable change records may link to files moved after that record was written.
            if len(parts) >= 2 and parts[-2] == "changes" and not target.startswith("../"):
                revision = git(ROOT, "log", "-1", "--format=%H", source, "--", entry).strip()
                if revision:
                    try:
                        git(ROOT, "cat-file", "-e", revision + ":" + target)
                        continue
                    except subprocess.CalledProcessError:
                        pass
            raise InventoryError(f"文档链接无效 {entry} -> {target}")


def storage_tool(folder: Path) -> str:
    archive = folder / "weed.tar.gz"
    binary = folder / "weed"
    url = "https://github.com/seaweedfs/seaweedfs/releases/download/4.59/linux_amd64.tar.gz"
    subprocess.run(["curl", "--proto", "=https", "-fsSL", "--max-time", "180", "--retry", "2",
                    "-o", str(archive), url], check=True)
    if hashlib.sha256(archive.read_bytes()).hexdigest() != "6d4d63ecde9772b34aea4a23d159179dab050ad5d0163d2718d619c88728d8ab":
        raise InventoryError("SeaweedFS 4.59 摘要不符")
    with binary.open("xb") as output:
        subprocess.run(["tar", "-xOzf", str(archive), "weed"], stdout=output, check=True)
    binary.chmod(0o700)
    return str(binary)


def run_checks(checks: set[str], report: dict[str, Any]) -> None:
    def execute(name: str, cwd: Path, args: list[str], **env: str) -> None:
        report["stage"] = name
        # Only this credential-free verification job emits build diagnostics.
        with TemporaryDirectory() as temp:
            log = Path(temp) / "build.log"
            with log.open("wb") as stream:
                result = subprocess.run(args, cwd=cwd, env={**os.environ, **env},
                                        stdout=stream, stderr=subprocess.STDOUT)
            if result.returncode and name == "monitoring":
                output = log.read_text(errors="replace")
                report["monitoring"] = {"failures": monitoring_failures(output)}
                frames = re.findall(r"(?m)^\s*at [^\n]*/CorrelationTests\.cs:line ([0-9]{1,5})\s*$", output)
                if frames:
                    report["monitoring"]["correlationLines"] = sorted(set(map(int, frames)))[:12]
            elif result.returncode and name != "dotnet" and not name.startswith("storage"):
                lines = log.read_text(errors="replace").splitlines()
                patterns = r"ERR_PNPM|error [A-Z]+[0-9]+|^Failed |^  Failed |^Error:|^FAIL |command not found|not found:|^Unhandled exception|^npm error"
                errors = [line for line in lines if re.search(patterns, line)]
                for line in errors[:15]:
                    if not re.search("password|secret|token|bearer|connectionstring|credential|://", line, re.I):
                        print("check: " + line[:220], file=sys.stderr)
        report["executed"].append({"name": name, "exit": result.returncode})
        if result.returncode:
            raise InventoryError(f"{name} 验证失败")

    if "docs" in checks:
        report["stage"] = "docs"
        check_docs(report["source"], report.get("base", ""))
        report["executed"].append({"name": "docs", "exit": 0})
    if "deploy" in checks:
        execute("deploy", ROOT, [sys.executable, "-m", "unittest", "discover", "-s", "deploy/tests"])
    for site in sorted(checks.intersection(SITES)):
        folder = ROOT / "apps" / site
        for command in ["install", "typecheck", "build"] + (["test"] if site != "sso" else []):
            args = ["corepack", "pnpm", command]
            if command == "install":
                args.append("--frozen-lockfile")
            execute(site + "/" + command, folder, args)
            if command == "install" and site != "sso" and not (folder / "vendor/vben/internal/vite-config/dist/index.mjs").is_file():
                raise InventoryError(f"{site} 缺少 Vben stub")
    if checks.intersection({"browser", "dotnet", "storage", "capacity", "monitoring"}):
        execute("restore", BACKEND, ["dotnet", "restore", "Nexus.slnx"])
        execute("release", BACKEND, ["dotnet", "build", "Nexus.slnx", "--no-restore", "-c", "Release"])
    if "dotnet" in checks:
        execute("worker-thumbnail", ROOT, [sys.executable, "deploy/tests/worker_linux.py"])
        # The opt-in renderer and capacity fixtures have independent dependency gates.
        selection = "FullyQualifiedName!~CapacityTests&FullyQualifiedName!~Isolated_renderer"
        selection += "&NexusSuite!=IsolatedAI&NexusSuite!=IsolatedS3"
        report["separateSuites"] = {
            "IsolatedAI": "AI 浏览器与 Node 文件适配器由独立联调环境验证",
            "IsolatedS3": "隔离存储专项使用独占回环桶",
        }
        required = ["ArchitectureTests", "WorkerTests", "NacosStartupTests"]
        if "browser" in checks:
            required += ["DeliveryTests", "FileSsoTests", "FileTransferTests"]
            execute("https", BACKEND, ["dotnet", "dev-certs", "https"])
        else:
            selection += "&(FullyQualifiedName!~Nexus.Iam.IntegrationTests|FullyQualifiedName~NacosStartupTests)"
        with TemporaryDirectory() as results:
            try:
                execute("dotnet", BACKEND, ["dotnet", "test", "Nexus.slnx", "--no-build", "-c", "Release",
                        "-m:1", "--logger", "trx", "--results-directory", results, "--filter", selection],
                        NEXUS_BROWSER="1" if "browser" in checks else "0")
            finally:
                report["trx"] = verify_results(Path(results), required)
            if not report["trx"]["ok"]:
                raise InventoryError("必测用例未通过或缺失")
    if checks.intersection({"storage", "capacity", "monitoring"}):
        execute("fixture-build", BACKEND, ["dotnet", "build", "Nexus.slnx", "--no-restore"])
    if "storage" in checks:
        report["stage"] = "storage-tool"
        with TemporaryDirectory() as folder_name:
            tool = storage_tool(Path(folder_name)) if os.getenv("GITHUB_ACTIONS") == "true" else os.getenv("WEED_BIN", "weed")
            cases = [
                ("storage", [], ["ResumableTests", "VersionTests",
                                 "Request_replay_finds_the_same_session_and_its_independent_completed_result"], None),
                ("storage-recovery", ["FullyQualifiedName~S3RecoveryTests&NexusSuite=IsolatedS3"],
                 ["Existing_object_survives_a_conditional_put_or_multipart_completionAsync"], 2),
                ("storage-rollback", ["virtual", "FullyQualifiedName~StorageRollbackTests"],
                 ["Switching_back_to_disk_preserves_both_sessions_and_version_historyAsync"], 1),
                ("storage-cleanup", ["cleanup"], [
                    "Worker_cleans_cancelled_and_expired_sessions_across_pages_but_preserves_active_upload_and_orphanAsync",
                    "Denied_deletion_preserves_shared_blob_for_retry_and_does_not_block_another_instanceAsync"], 2),
            ]
            for name, args, required, count in cases:
                results = Path(folder_name) / name
                try:
                    execute(name, BACKEND, ["bash", FILE + "/Fixtures/run-s3.sh", *args],
                            WEED_BIN=tool, DOTNET_PROCESSOR_COUNT="2", NEXUS_S3_RESULTS=str(results),
                            NEXUS_FILE_TEST_WORKER_SECONDS="600")
                finally:
                    report[name] = verify_results(results, required)
                    if count is not None and report[name]["actual"] != count:
                        report[name]["ok"] = False
                if not report[name]["ok"]:
                    raise InventoryError(f"{name} 缺少成功证据")
    if "capacity" in checks:
        execute("capacity", BACKEND, [sys.executable, FILE + "/Capacity/run.py", "ci"])
    if "monitoring" in checks:
        monitoring = BACKEND / "observability"
        with TemporaryDirectory() as folder:
            execute("monitoring-tools", monitoring, ["sh", "prepare-grafana.sh"], GRAFANA_FILES=folder)
            execute("monitoring", monitoring, [sys.executable, "-m", "unittest", "discover"], GRAFANA_FILES=folder)


def staging_merge(event: str, payload: dict[str, Any], source: str, pulls: list[dict[str, Any]]) -> bool:
    if event != "push" or payload.get("ref") != "refs/heads/staging":
        return False
    if any(payload.get(flag) is not False for flag in ("created", "deleted", "forced")):
        return False
    if not re.fullmatch("[0-9a-f]{40}", source) or source != payload.get("after"):
        raise InventoryError("检出版本与 staging 分支推送不一致")
    repo = payload["repository"]["full_name"]
    return any(pr.get("state") == "closed" and pr.get("merged_at") and pr.get("merge_commit_sha") == source
               and pr["base"]["ref"] == "staging" and pr["base"]["repo"]["full_name"] == repo for pr in pulls)


def checks_for(selected: set[str], staging: bool) -> set[str]:
    checks = selected.copy()
    if checks - {"docs"}:
        checks.add("deploy")
        if staging:
            checks.update(["browser", "dotnet", *SITES])
    return checks


def main() -> int:
    report: dict[str, Any] = {"source": git(ROOT, "rev-parse", "HEAD").strip(),
                             "executed": [], "ok": False, "stage": "budget"}
    try:
        budget(os.environ.get("CI_MINUTES", ""), os.getenv("PUBLIC_STANDARD_RUNNER") == "true")
        report["stage"] = "inventory"
        projects = impact_projects(ROOT)
        event = os.environ["GITHUB_EVENT_NAME"]
        merged = False
        if event in ("push", "pull_request"):
            payload = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
            if event == "push" and payload.get("ref") == "refs/heads/staging":
                pulls = json.loads(Path(os.environ["STAGING_PULLS"]).read_text())
                merged = staging_merge(event, payload, report["source"], pulls)
                report["stagingMerge"] = merged
            plan = analyze(ROOT, projects, "pr" if event == "pull_request" else "push", os.environ["BASE_SHA"])
            if plan["baselines"] and not plan["full"]:
                report["base"] = plan["baselines"][0]
            staging_pr = event == "pull_request" and payload["pull_request"]["base"]["ref"] == "staging"
            checks = checks_for(set(plan["verify"]), staging_pr or merged)
        else:
            checks = ALL_CHECKS
        report["expected"] = sorted(checks)
        run_checks(checks, report)
        if merged and checks - {"docs"}:
            with Path(os.environ["GITHUB_OUTPUT"]).open("a") as output:
                output.write("deliver=true\n")
        report["ok"] = True
        report["stage"] = "verified"
    except InventoryError as error:
        print(f"::error::{error}", file=sys.stderr)
    except (KeyError, OSError, ValueError, subprocess.SubprocessError, ElementTree.ParseError):
        print("::error::验证环境或输入无效", file=sys.stderr)
    print(json.dumps(report, ensure_ascii=False))
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
