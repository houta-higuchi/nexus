"""R09，使用相同发布物在独立测试工作区切换 OTLP 目标。"""
from contextlib import contextmanager
from http.client import HTTPConnection, RemoteDisconnected
import json
import socket
from urllib.parse import urlsplit
from pathlib import Path
import secrets
import tempfile
import unittest

from grafana import isolated_grafana
from http_metrics import BOUNDS
from signoz import ROOT, isolated_stack, wait_for
from switch import Original, publish, replay, verify
from test_agent import available
import test_iam


def probe(url, path, *, grpc=False):
    address = urlsplit(url)
    try:
        if grpc:
            # Docker 端口代理可能接受 TCP 连接。等待 h2 服务端的首个帧。
            with socket.create_connection((address.hostname, address.port), timeout=2) as channel:
                channel.sendall(b"PRI * HTTP/2.0\r\n\r\nSM\r\n\r\n" + bytes.fromhex("000000040000000000"))
                return bool(channel.recv(9))
        client = HTTPConnection(address.hostname, address.port, timeout=2)
        try:
            if path == "/v1/logs":
                client.request("POST", path, b"{}", {"Content-Type": "application/json"})
            else:
                client.request("GET", path)
            return bool(client.getresponse().status)
        finally:
            client.close()
    except (ConnectionError, RemoteDisconnected, socket.timeout, TimeoutError):
        return False


@contextmanager
def block_original(stack):
    def reachable():
        return [probe(stack.http, "/v1/logs"), probe(stack.grpc, "", grpc=True),
                probe(stack.api.url, "/api/v1/health")]

    wait_for("原平台入口未就绪", lambda: all(reachable()))
    try:
        stack.compose("pause", "collector", "signoz")
        if any(reachable()):
            raise AssertionError("原平台仍可响应")
        print("原 OTLP HTTP、gRPC 与 SigNoz API 已阻断", flush=True)
        yield
        if any(reachable()):
            raise AssertionError("第二轮结束前原平台已恢复")
    finally:
        stack.compose("unpause", "collector", "signoz")
        wait_for("原平台入口未恢复", lambda: all(reachable()))
        print("原平台入口已恢复", flush=True)


def run_round(release, endpoint):
    verify(release)
    result = replay(release, endpoint)
    verify(release)
    return result


class BackendSwitch(unittest.TestCase):
    def test_switch(self):
        with tempfile.TemporaryDirectory() as directory, isolated_stack() as stack:
            release = publish(Path(directory) / "release")
            evidence = Path(tempfile.mkdtemp(prefix=".local-switch-", dir=ROOT)) / "manifest.json"
            evidence.write_bytes((release / "manifest.json").read_bytes())
            print(evidence, flush=True)
            account = ("switch@nexus.test", secrets.token_hex(16) + "Aa8!")
            stack.api.register(*account)
            first = run_round(release, stack.http)
            self.compare(Original(stack.api.login(*account)), *first)
            with isolated_grafana() as target, block_original(stack):
                second = run_round(release, target.endpoint)
                self.compare(target, *second)
            last = run_round(release, stack.http)
            original = Original(stack.api.login(*account))
            self.compare(original, *last)
            self.check_isolation(original, first, second, last)
            verify(release)

    def compare(self, platform, start, end, suffix, responses):
        gateway, auth, iam, agent = (name + suffix for name in
                                     ("nexus-iam-gateway", "nexus-auth-server", "nexus-iam-api", "nexus-agent"))
        self.assertEqual(set(responses), {"allowed", "denied", "outage", "logout"})
        self.assertEqual(len(set(responses.values())), 4)
        logs = []
        for service in (gateway, auth, iam, agent):
            expected = set(responses.values()) - {responses["logout"]}
            if service == auth:
                expected = {responses["logout"]}
            if service == agent:
                expected = set()
            logs.extend(available(service, lambda: platform.logs(start, end, service, expected)))
        self.safe(logs)
        traces = set()
        identities = {}
        for scenario, status in (("allowed", 200), ("denied", 403), ("outage", 503), ("logout", 204), ("agent", None)):
            service = agent if scenario == "agent" else auth if scenario == "logout" else gateway
            entry, = [log for log in logs if log["resources_string"]["service.name"] == service and
                      log["attributes_string"].get("CorrelationId") == responses.get(scenario) and
                      log["severity_number"] == 9]
            trace = entry["trace_id"]
            self.assertRegex(trace, r"^[0-9a-f]{32}$")
            self.assertNotIn(trace, traces)
            traces.add(trace)
            spans = available(scenario, lambda: platform.trace(trace))
            self.safe(spans)
            self.assertEqual({span["trace_id"] for span in spans}, {trace})
            self.assertEqual(len(spans), len({span["span_id"] for span in spans}))
            linked = [log for log in logs if log["trace_id"] == trace]
            for resource in [s["resource"] for s in spans] + [log["resources_string"] for log in linked]:
                name, instance = resource["service.name"], resource["service.instance.id"]
                self.assertTrue(instance)
                self.assertEqual(identities.setdefault(name, instance), instance)
            if scenario == "agent":
                self.agent(spans, entry)
            else:
                test_iam.IamPlatform().check_trace(scenario, status, responses[scenario], entry,
                                                  linked, spans, gateway, auth, iam)
            print(scenario, len(spans), len(linked), flush=True)
        self.assertEqual(set(identities), {gateway, auth, iam, agent})
        self.assertEqual(len(set(identities.values())), 4)
        data = available("HTTP 与 AI 指标", lambda: platform.metrics(start, end, iam, agent))
        self.measurements(data, logs, iam, agent)

    def safe(self, data):
        test_iam.IamPlatform().check_safe(data)
        self.assertFalse("sentinel-" in json.dumps(data), "平台返回了敏感内容")

    def agent(self, spans, log):
        root, = [s for s in spans if s["name"] == "invoke_agent knowledge"]
        self.assertEqual(len(spans), 16)
        self.assertEqual(log["span_id"], root["span_id"])
        retrieval, = [s for s in spans if s["name"] == "retrieval knowledge"]
        self.assertEqual(retrieval["parent_span_id"], root["span_id"])
        self.assertEqual(retrieval["attributes"]["nexus.ai.candidates"], 5)
        self.assertEqual(root["attributes"]["nexus.ai.iterations"], 3)
        decisions = {s["span_id"]: s["attributes"]["nexus.ai.iteration"] for s in spans
                     if s["name"] == "decision" and s["parent_span_id"] == root["span_id"]}
        self.assertCountEqual(decisions.values(), [1, 2, 3])
        models = [s for s in spans if s["name"] == "chat nexus-chat"]
        self.assertCountEqual([decisions[s["parent_span_id"]] for s in models], [1, 2, 2, 3])
        self.assertEqual(sum(s["has_error"] for s in models), 1)
        tools = [s for s in spans if s["name"].startswith("execute_tool ")]
        self.assertEqual([decisions[s["parent_span_id"]] for s in tools], [1, 1])
        for tool in tools:
            call, = [s for s in spans if s["name"] == "http.client" and s["parent_span_id"] == tool["span_id"]]
            self.assertTrue(any(s["name"] == "http.server" and s["parent_span_id"] == call["span_id"] for s in spans))
        self.assertEqual(sum(s["attributes"]["nexus.ai.usage"] == "unknown" for s in models), 1)
        for key, count in (("input_tokens", 360), ("output_tokens", 90), ("cache_read.input_tokens", 60)):
            self.assertEqual(sum(s["attributes"].get("gen_ai.usage." + key, 0) for s in models), count)

    def measurements(self, data, logs, iam, agent):
        self.safe(data)
        readings = {}
        for labels, value in data:
            if labels["__name__"] == "http.server.request.duration.sum":
                self.assertEqual(labels["unit"], "s")
            service = labels["service.name"]
            boundary = float(labels["le"]) if "le" in labels else None
            key = (service, labels["__name__"], labels.get("nexus.http.result"), boundary, labels.get("nexus.ai.token.type"))
            readings[key] = readings.get(key, 0) + value

        def get(name, result=None, le=None, token=None):
            return readings[(agent if name.startswith("nexus.ai.") else iam, name, result, le, token)]

        # 一次目录冷读、三次获准的决策和三次业务请求。拒绝和故障各有一次决策。
        for result, status, count in (("success", 200, 7), ("forbidden", 403, 1), ("error", 503, 1)):
            self.assertEqual(get("nexus.http.server.requests", result), count)
            name = "http.server.request.duration."
            self.assertEqual(get(name + "count", result), count)
            self.assertEqual(get(name + "bucket", result, float("inf")), count)
            elapsed = [log["attributes_number"]["ElapsedMs"] / 1000 for log in logs
                       if log["resources_string"]["service.name"] == iam and log["severity_number"] == 9 and
                       log["attributes_string"].get("CorrelationId") and log["attributes_number"]["StatusCode"] == status]
            self.assertEqual(len(elapsed), count)
            self.assertAlmostEqual(get(name + "sum", result), sum(elapsed), delta=sum(elapsed) * .006)
            for bound in BOUNDS:
                self.assertEqual(get(name + "bucket", result, bound), sum(t <= bound for t in elapsed))

        for metric, count in [("model.attempts", 4), ("model.retries", 1), ("tool.calls", 2),
                              ("usage.unknown", 1), ("agent.iterations.count", 1), ("agent.iterations.sum", 3)]:
            self.assertEqual(get("nexus.ai." + metric), count)
        for kind, count in (("input", 360), ("output", 90), ("cache_read", 60)):
            self.assertEqual(get("nexus.ai.tokens", token=kind), count)
        for le in (0, 1, 2, 3, 4, 8, 16, float("inf")):
            self.assertEqual(get("nexus.ai.agent.iterations.bucket", le=le), int(le >= 3))
        print("HTTP 7/1/1，AI 3/4/1/2，Token 360/90/60", flush=True)

    def check_isolation(self, original, first, second, last):
        self.assertLess(first[1], second[0])
        self.assertLess(second[1], last[0])
        self.assertEqual(len({first[2], second[2], last[2]}), 3)
        start, end, suffix, _ = second
        for service in ("nexus-iam-gateway", "nexus-auth-server", "nexus-iam-api", "nexus-agent"):
            for signal in ("traces", "logs"):
                result = original.api.query(start, {"signal": signal, "limit": 1,
                                           "filter": {"expression": f"service.name = '{service + suffix}'"}}, end)
                self.assertFalse(result.get("rows"))
        self.assertFalse(original.metrics(start, end, "nexus-iam-api" + suffix, "nexus-agent" + suffix))
