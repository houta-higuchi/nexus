"""在隔离工作区回放已发布的合成 Agent。仅平台测试适配层识别 SigNoz API。"""
import json
import os
from pathlib import Path
import re
import secrets
import socket
import subprocess
import tempfile
import time
import unittest
from urllib.request import Request
from urllib.error import HTTPError

from signoz import LOCAL, ROOT, isolated_stack, wait_for


def publish(directory):
    project = ROOT.parent / "framework/test/Nexus.Agent.TestBase"
    subprocess.run(["dotnet", "publish", str(project), "-m:1", "-c", "Release", "-o", str(directory)],
                   cwd=ROOT.parent, check=True, timeout=600, env=dict(os.environ, DOTNET_PROCESSOR_COUNT="1"))
    return Path(directory) / "Nexus.Agent.TestBase.dll"


def replay(dll, endpoint, service, scenario="normal", ratio=1):
    """单个进程只发一次问答，调用者负责确定已发布文件和时间窗。"""
    env = dict(os.environ, DOTNET_PROCESSOR_COUNT="1", DOTNET_ENVIRONMENT="Testing",
               Nexus__Observability__ServiceName=service, Nexus__Observability__Enabled="true",
               Nexus__Observability__Otlp__Endpoint=endpoint, Nexus__Observability__Otlp__Protocol="HttpProtobuf",
               Nexus__Observability__Tracing__SamplingRatio=str(ratio))
    subprocess.run(["dotnet", str(Path(dll).resolve()), "--Scenario", scenario],
                   cwd=Path(dll).resolve().parent, env=env, check=True, timeout=120)


def model_price(api):
    """从隔离平台读取每百万 Token 的价格，缓存读已包含在输入内。"""
    path = "/api/v1/llm_pricing_rules"

    def find():
        return next((r for r in api.request(path + "?limit=100")["items"] or []
                     if r["modelName"] == "nexus-chat" and r["provider"] == "nexus.synthetic"), None)

    rule = find()
    if not rule:
        data = {"modelName": "nexus-chat", "provider": "nexus.synthetic", "modelPattern": ["nexus-chat"],
                "enabled": True, "unit": "per_million_tokens", "pricing": {
                    "input": 2, "output": 8, "cache": {"mode": "subtract", "read": 0.5, "write": 0}}}
        headers = {"Authorization": "Bearer " + api.token, "Content-Type": "application/json"}
        req = Request(api.url + path, json.dumps({"rules": [data]}).encode(), headers, method="PUT")
        with LOCAL.open(req, timeout=15):
            pass
        rule = find()
    if not rule or not rule["enabled"] or rule["unit"] != "per_million_tokens" or rule["pricing"]["cache"]["mode"] != "subtract":
        raise AssertionError("未读到启用的合成模型价格")
    return rule["pricing"]


def available(description, fetch):
    def query():
        try:
            return fetch()
        except socket.timeout:  # Python 3.9 中独立于 TimeoutError
            return None
        except HTTPError as error:
            if error.code != 404:
                raise
            return None
    return wait_for(description, query)


def rows(api, start, signal, service):
    result = api.query(start, {"signal": signal, "limit": 100,
                               "filter": {"expression": f"service.name = '{service}'"}})
    return [row["data"] for row in result.get("rows") or []]


def metric(api, start, service, name, dimension=None):
    groups = [{"name": "service.name", "fieldContext": "resource", "fieldDataType": "string"}]
    if dimension:
        groups.append({"name": dimension, "fieldContext": "attribute", "fieldDataType": "string"})
    result = api.query(start, {
        "signal": "metrics", "stepInterval": 15, "groupBy": groups,
        "aggregations": [{"metricName": "nexus.ai." + name, "timeAggregation": "max", "spaceAggregation": "max"}]})
    values = {}
    for group in result.get("aggregations") or []:
        for series in group.get("series") or []:
            labels = {label["key"]["name"]: label["value"] for label in series["labels"]}
            if labels.get("service.name") == service and series["values"]:
                values[labels.get(dimension)] = max(point["value"] for point in series["values"])
    return values


def iteration_buckets(api, start, service):
    # 一个进程、一次执行。按同一时间序列取累计值，避免把接收端重发算成新执行。
    if not re.fullmatch("nexus-[a-z0-9-]+", service):
        raise ValueError("Invalid test service")
    sql = f"""
        SELECT JSONExtractString(series.labels_raw, 'le') AS boundary, max(value) AS observations
        FROM signoz_metrics.distributed_samples_v4 AS points
        GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS labels_raw
            FROM signoz_metrics.distributed_time_series_v4
            WHERE metric_name = 'nexus.ai.agent.iterations.bucket'
              AND JSONExtractString(labels, 'service.name') = '{service}'
            GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE metric_name = 'nexus.ai.agent.iterations.bucket'
          AND unix_milli >= $start_timestamp_ms AND unix_milli < $end_timestamp_ms
        GROUP BY boundary"""
    response = api.request("/api/v5/query_range", {
        "schemaVersion": "v1", "start": start, "end": int(time.time() * 1000), "requestType": "scalar",
        "compositeQuery": {"queries": [{"type": "clickhouse_sql", "spec": {"name": "A", "query": sql}}]},
        "formatOptions": {"formatTableResultForUI": True, "fillGaps": False}, "noCache": True})
    return dict(response["data"]["results"][0]["data"] or [])


class AgentPlatform(unittest.TestCase):
    def test_agent(self):
        with tempfile.TemporaryDirectory() as publish_dir:
            dll = publish(publish_dir)
            with isolated_stack() as stack:
                account = ("agent@nexus.test", secrets.token_hex(16) + "Aa8!")
                stack.api.register(*account)
                self.verify(stack.api.login(*account), stack.http, dll)

    def verify(self, api, endpoint, dll):
        price = model_price(api)
        start = int(time.time() * 1000) - 90000
        service = "nexus-agent-" + secrets.token_hex(5)
        print(f"查询 {service}，起始毫秒 {start}", flush=True)
        replay(dll, endpoint, service)
        replay(dll, endpoint, service + "-unsampled", ratio=0)
        self.verify_results(api, start, service, price)

    def verify_results(self, api, start, service, price):
        def read(name, dimension=None, identity=service):
            result = available(name, lambda: metric(api, start, identity, name, dimension))
            self.assertNotIn("sentinel-", json.dumps(result))
            return result

        traces = available("Agent 追踪", lambda: rows(api, start, "traces", service))
        trace_id, = {entry["trace_id"] for entry in traces}
        waterfall = available("Agent 瀑布图", lambda: api.request(f"/api/v4/traces/{trace_id}/waterfall", {}))
        self.assertFalse(waterfall["hasMissingSpans"])
        spans = waterfall["spans"]
        logs = available("Agent 日志", lambda: rows(api, start, "logs", service))
        self.assertEqual(len(logs), 1)
        self.assertEqual(len(spans), 16)
        self.assertEqual({s["span_id"] for s in traces}, {s["span_id"] for s in spans})
        self.assertNotIn("sentinel-", json.dumps([spans, logs]))
        root, = [s for s in spans if s["name"] == "invoke_agent knowledge"]
        self.assertEqual({root["trace_id"]}, {s["trace_id"] for s in spans})
        self.assertEqual(root["attributes"]["nexus.ai.iterations"], 3)
        self.assertEqual(root["attributes"]["gen_ai.agent.name"], "knowledge")
        self.assertEqual(root["attributes"]["gen_ai.operation.name"], "invoke_agent")
        self.assertTrue(any(log["trace_id"] == root["trace_id"] and log["span_id"] == root["span_id"]
                            for log in logs))
        retrieval, = [s for s in spans if s["name"] == "retrieval knowledge"]
        self.assertGreater(retrieval["duration_nano"], 0)
        self.assertEqual(retrieval["attributes"]["nexus.ai.candidates"], 5)
        tools = [s for s in spans if s["name"].startswith("execute_tool ")]
        self.assertEqual(len(tools), 2)
        for tool in tools:
            call, = [s for s in spans if s["name"] == "http.client" and s["parent_span_id"] == tool["span_id"]]
            self.assertTrue(any(s["name"] == "http.server" and s["parent_span_id"] == call["span_id"] for s in spans))
        models = [s for s in spans if s["name"] == "chat nexus-chat"]
        self.assertEqual(len(models), 4)
        cost = 0
        unknown = 0
        for span in models:
            tags = span["attributes"]
            self.assertEqual(tags["gen_ai.operation.name"], "chat")
            self.assertEqual(tags["gen_ai.provider.name"], "nexus.synthetic")
            self.assertEqual(tags["gen_ai.request.model"], "nexus-chat")
            if tags["nexus.ai.usage"] == "unknown":
                unknown += 1
                self.assertFalse(any(key.startswith("gen_ai.usage.") for key in tags))
                continue
            self.assertEqual(tags["gen_ai.response.model"], "nexus-chat-v1")
            self.assertGreater(tags["gen_ai.response.time_to_first_chunk"], 0)
            inputs = tags["gen_ai.usage.input_tokens"]
            outputs = tags["gen_ai.usage.output_tokens"]
            cached = tags["gen_ai.usage.cache_read.input_tokens"]
            self.assertEqual((inputs, outputs, cached), (120, 30, 20))
            cost += (inputs - cached) * price["input"] + cached * price["cache"]["read"] + outputs * price["output"]
        self.assertEqual(unknown, 1)
        self.assertAlmostEqual(cost / 1_000_000, 0.00135)
        for identity in (service, service + "-unsampled"):
            self.assertEqual(read("tokens", "nexus.ai.token.type", identity), {"input": 360, "output": 90, "cache_read": 60})
            self.assertEqual(read("usage.unknown", identity=identity), {None: 1})
            self.assertEqual(read("agent.iterations.count", identity=identity), {None: 1})
            self.assertEqual(read("agent.iterations.sum", identity=identity), {None: 3})
            buckets = available("循环次数分布", lambda: iteration_buckets(api, start, identity))
            self.assertEqual((buckets["2"], buckets["3"], buckets["+Inf"]), (0, 1, 1))
        self.assertFalse(rows(api, start, "traces", service + "-unsampled"))
        unsampled = available("零采样日志", lambda: rows(api, start, "logs", service + "-unsampled"))
        self.assertEqual(len(unsampled), 1)
        self.assertNotIn("sentinel-", json.dumps(unsampled))
        print(f"{len(spans)} 个 Span，已知用量的样本成本 {cost / 1_000_000} USD，结束毫秒 {int(time.time() * 1000)}")
