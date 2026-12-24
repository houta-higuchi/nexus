"""一次发布，冻结宿主、模拟 Agent 和导出逻辑。"""
import hashlib
import json
from pathlib import Path
import re
import secrets
import subprocess
import time

from signoz import ROOT
import test_agent
import test_iam


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def snapshot(directory):
    base = ROOT.parent
    files = subprocess.check_output(["git", "ls-files", "-co", "--exclude-standard", "-z"],
                                    text=True, cwd=base).split("\0")
    sources = {}
    for name in files:
        if not name.endswith((".cs", ".csproj", ".props", ".targets", ".json")):
            continue
        if name.startswith("observability/"):
            continue
        if "test" in Path(name).parts and "/test/Nexus.Agent.TestBase/" not in name:
            continue
        path = base / name
        if re.search(rb"signoz|grafana|clickhouse|\btempo\b|\bloki\b|prometheus|mimir|/api/v[145]/(query|traces)",
                     path.read_bytes(), re.I):
            raise AssertionError(f"平台依赖越界 {name}")
        sources[name] = digest(path)
    result = {"sources": sources}
    for host in ("iam", "agent"):
        folder = directory / host
        result[host] = {str(p.relative_to(folder)): digest(p) for p in folder.rglob("*") if p.is_file()}
    for name in ("Nexus.WebGateway", "Nexus.AuthServer", "Nexus.Iam.HttpApi.Host", "Nexus.Iam.IntegrationTests"):
        if name + ".dll" not in result["iam"]:
            raise AssertionError(name)
    if "Nexus.Agent.TestBase.dll" not in result["agent"]:
        raise AssertionError("Agent")
    return json.dumps(result, sort_keys=True, indent=2)


def publish(directory):
    directory.mkdir(exist_ok=False)
    test_iam.publish(directory / "iam")
    test_agent.publish(directory / "agent")
    (directory / "manifest.json").write_text(snapshot(directory))
    return directory


def verify(directory):
    manifest = directory / "manifest.json"
    if snapshot(directory) != manifest.read_text():
        raise AssertionError("发布文件或源码已变更")
    print("SHA-256", digest(manifest), flush=True)


def replay(release, endpoint):
    suffix = "-" + secrets.token_hex(5)
    start = time.time_ns() // 1_000_000
    print(f"开始 {suffix} · {start} ms", flush=True)
    responses = test_iam.replay(release / "iam/Nexus.Iam.IntegrationTests.dll", endpoint, suffix)
    test_agent.replay(release / "agent/Nexus.Agent.TestBase.dll", endpoint, "nexus-agent" + suffix)
    end = time.time_ns() // 1_000_000 + 1
    print(f"结束 {suffix} · {end} ms", flush=True)
    return start, end, suffix, responses


class Original:
    def __init__(self, api):
        self.api = api

    def trace(self, trace):
        return test_iam.waterfall(self.api, trace)

    def logs(self, start, end, service, expected):
        result = self.api.query(start, {"signal": "logs", "limit": 1000,
                                       "filter": {"expression": f"service.name = '{service}'"}}, end)
        records = [row["data"] for row in result.get("rows") or []]
        found = {row["attributes_string"].get("CorrelationId") for row in records if row["severity_number"] == 9}
        return records if expected <= found else None

    def metrics(self, start, end, iam, agent):
        # 每轮全新进程，从 0 开始。每条累计序列取最大值，不能按上报批次累加。
        if not all(re.fullmatch(r"nexus-[a-z0-9-]+", s) for s in (iam, agent)):
            raise ValueError("Invalid service name")
        sql = f"""
            SELECT series.labels_raw AS dimensions, series.measure AS measure, max(value) AS observed
            FROM signoz_metrics.distributed_samples_v4 AS points
            GLOBAL INNER JOIN (
                SELECT fingerprint, any(labels) AS labels_raw, any(unit) AS measure
                FROM signoz_metrics.distributed_time_series_v4
                WHERE JSONExtractString(labels, 'service.name') IN ('{iam}', '{agent}')
                  AND (metric_name LIKE 'http.server.request.duration.%' OR metric_name = 'nexus.http.server.requests'
                       OR metric_name LIKE 'nexus.ai.%')
                GROUP BY fingerprint
            ) AS series USING fingerprint
            WHERE unix_milli >= $start_timestamp_ms AND unix_milli < $end_timestamp_ms
            GROUP BY dimensions, measure"""
        response = self.api.request("/api/v5/query_range", {
            "schemaVersion": "v1", "start": start, "end": end, "requestType": "scalar",
            "compositeQuery": {"queries": [{"type": "clickhouse_sql", "spec": {"name": "A", "query": sql}}]},
            "formatOptions": {"formatTableResultForUI": True, "fillGaps": False}, "noCache": True})
        rows = response["data"]["results"][0]["data"] or []
        return [(dict(json.loads(labels), unit=unit), count) for labels, unit, count in rows]
