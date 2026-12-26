"""用发布后的 IAM 集成测试驱动三个宿主，从响应关联 ID 开始回查。"""
import json
import os
from pathlib import Path
import secrets
import subprocess
import tempfile
import time
import unittest

from signoz import ROOT, isolated_stack
from test_agent import available


def publish(directory):
    project = ROOT.parent / "modules/iam/test/Nexus.Iam.IntegrationTests"
    subprocess.run(["dotnet", "publish", str(project), "-m:1", "-c", "Release", "-o", str(directory)],
                   cwd=ROOT.parent, check=True, timeout=900, env=dict(os.environ, DOTNET_PROCESSOR_COUNT="1"))
    return Path(directory) / "Nexus.Iam.IntegrationTests.dll"


def replay(dll, endpoint, suffix):
    with tempfile.TemporaryDirectory() as tmp:
        output = Path(tmp) / "responses.json"
        subprocess.run(["dotnet", "vstest", str(Path(dll).resolve()),
                        "--TestCaseFilter:FullyQualifiedName~Gateway_replaces_external_id",
                        "--ResultsDirectory:" + tmp], cwd=ROOT.parent, check=True, timeout=600,
                       env=dict(os.environ, DOTNET_PROCESSOR_COUNT="1", NEXUS_IAM_OTLP=endpoint,
                                NEXUS_IAM_RESPONSES=str(output), NEXUS_IAM_SUFFIX=suffix))
        return json.loads(output.read_text())


class IamPlatform(unittest.TestCase):
    def test_iam(self):
        with tempfile.TemporaryDirectory() as directory:
            dll = publish(directory)
            with isolated_stack() as stack:
                account = ("iam@nexus.test", secrets.token_hex(16) + "Aa8!")
                stack.api.register(*account)
                self.verify(stack.api.login(*account), stack.http, dll)

    def verify(self, api, endpoint, dll):
        suffix = "-" + secrets.token_hex(5)
        start = time.time_ns() // 1_000_000
        responses = replay(dll, endpoint, suffix)
        self.verify_results(api, start, suffix, responses)

    def verify_results(self, api, start, suffix, responses):
        self.assertRegex(suffix, r"^-[a-z0-9-]+$")
        self.assertEqual(set(responses), {"allowed", "denied", "outage", "logout"})
        self.assertEqual(len(set(responses.values())), 4)
        gateway, auth, iam = (name + suffix for name in ("nexus-iam-gateway", "nexus-auth-server", "nexus-iam-api"))
        identities = {}
        trace_ids = set()
        # 新工作区可能尚未索引自定义字段，按服务取回原始日志后精确匹配响应 ID。
        services = (gateway, auth, iam)
        records = []
        for service in services:
            expected = {responses["logout"]} if service == auth else set(responses.values()) - {responses["logout"]}
            records.extend(available(service, lambda: request_logs(api, start, service, expected)))
        self.check_safe(records)
        for scenario, status in (("allowed", 200), ("denied", 403), ("outage", 503), ("logout", 204)):
            request_id = responses[scenario]
            service = auth if scenario == "logout" else gateway
            entry = [log for log in records if log["resources_string"]["service.name"] == service and
                     log["attributes_string"].get("CorrelationId") == request_id and log["severity_number"] == 9]
            self.assertEqual(len(entry), 1)
            root_log = entry[0]
            trace = root_log["trace_id"]
            self.assertRegex(trace, r"^[a-f0-9]{32}$")
            self.assertNotIn(trace, trace_ids)
            self.assertNotEqual(trace, "1" * 32)
            trace_ids.add(trace)
            spans = available(scenario, lambda: waterfall(api, trace))
            logs = [log for log in records if log["trace_id"] == trace]
            self.check_safe([logs, spans])
            self.assertEqual({s["trace_id"] for s in spans}, {trace})
            self.assertEqual(len(spans), len({s["span_id"] for s in spans}))
            for resource in [s["resource"] for s in spans] + [log["resources_string"] for log in logs]:
                name, instance = resource["service.name"], resource["service.instance.id"]
                self.assertTrue(instance)
                self.assertEqual(identities.setdefault(name, instance), instance)
            self.check_trace(scenario, status, request_id, root_log, logs, spans, gateway, auth, iam)
            print(f"{scenario} {status} · {len(spans)} 个 Span · {len(logs)} 条日志", flush=True)
        self.assertEqual(set(identities), {gateway, auth, iam})
        self.assertEqual(len(set(identities.values())), 3)
        labels = available("指标标签", lambda: metric_labels(api, start, services))
        self.check_safe(labels)
        self.assertEqual({row["service.name"] for row in labels}, set(services))
        print(f"IAM {suffix} · {start}～{time.time_ns() // 1_000_000} ms · {len(labels)} 组指标标签", flush=True)

    def check_safe(self, records):
        text = json.dumps(records)
        for marker in ("private-", "iam-web:ticket:", "iam-web:session:", "acce55deed", "CfDJ8", "eyJhbG", "?requestId="):
            self.assertFalse(marker in text, "平台返回了敏感内容")

    def check_trace(self, scenario, status, request_id, root_log, logs, spans, gateway, auth, iam):
        def children(service, name, parent):
            return [s for s in spans if s["resource"]["service.name"] == service and s["name"] == name
                    and s["parent_span_id"] == (parent["span_id"] if parent else "")]

        def one(service, name, parent, code=None):
            matches = children(service, name, parent)
            self.assertEqual(len(matches), 1, f"{scenario} {service} {name}")
            span = matches[0]
            self.assertGreater(span["duration_nano"], 0)
            if code is not None:
                self.assertEqual(span["attributes"]["http.response.status_code"], code)
                self.assertEqual(span["has_error"], code >= 500)
            return span

        def summary(service, span):
            matches = [log for log in logs if log["resources_string"]["service.name"] == service and
                       log["span_id"] == span["span_id"] and log["severity_number"] == 9 and
                       log["attributes_string"].get("CorrelationId") == request_id]
            self.assertEqual(len(matches), 1)
            self.assertEqual(matches[0]["attributes_number"]["StatusCode"], status)

        root_service = auth if scenario == "logout" else gateway
        root = one(root_service, "http.server", None, status)
        self.assertEqual(root["span_id"], root_log["span_id"])
        summary(root_service, root)
        if scenario == "logout":
            one(auth, "http.logout", root, 503)
            return

        def session(parent):
            server = one(auth, "http.server", parent, 200)
            one(auth, "SessionLifecycleAppService.ValidateAsync", server)

        session(one(gateway, "http.oidc", root, 200))
        cache = children(gateway, "redis.command", root)
        self.assertTrue(any(s["attributes"].get("nexus.redis.command") == "GET" and
                            s["attributes"]["nexus.redis.result"] == "success" and
                            s["duration_nano"] > 0 for s in cache))
        # 首个拒绝请求冷读目录，后续复用目录。每次重新决策，许可后才调用业务入口。
        proxies = children(gateway, "http.proxy", root)
        self.assertEqual(len(proxies), 1 if scenario == "outage" else 2)
        arrivals = [one(iam, "http.server", proxy, proxy["attributes"]["http.response.status_code"])
                    for proxy in proxies]
        if scenario == "denied":
            directory, = [span for span in arrivals if not children(iam, "http.client", span)]
            self.assertEqual(directory["attributes"]["http.response.status_code"], 200)
            arrivals.remove(directory)
        if scenario == "allowed":
            api, = [span for span in arrivals if children(iam, "AuditAppService.GetListAsync", span)]
            decision, = [span for span in arrivals if span != api]
            self.assertEqual(decision["attributes"]["http.response.status_code"], 200)
            session(one(iam, "http.client", decision, 200))
        else:
            api, = arrivals
        self.assertEqual(api["attributes"]["http.response.status_code"], status)
        summary(iam, api)
        issuer = one(iam, "http.client", api)
        servers = {"allowed": 6, "denied": 5, "outage": 3}
        self.assertEqual(sum(s["name"] == "http.server" for s in spans), servers[scenario])
        if scenario == "outage":
            self.assertTrue(issuer["has_error"])
            self.assertFalse(children(auth, "http.server", issuer))
            errors = [log for log in logs if log["severity_number"] >= 17]
            self.assertEqual(len(errors), 1)
            error = errors[0]
            self.assertEqual(error["span_id"], api["span_id"])
            fields = error["attributes_string"]
            self.assertEqual(fields["CorrelationId"], request_id)
            self.assertEqual(fields["ErrorCode"], "Unavailable")
            self.assertEqual(fields["ExceptionType"], "HttpRequestException")
            self.assertTrue(fields["SafeStack"])
        else:
            self.assertFalse(issuer["has_error"])
            session(issuer)
        if scenario == "allowed":
            service = one(iam, "AuditAppService.GetListAsync", api)
            history = one(iam, "SecurityHistoryAppService.ListAsync", service)
            queries = children(iam, "SELECT", history)
            self.assertTrue(any(s["attributes"]["db.operation.name"] == "SELECT" and
                                s["duration_nano"] > 0 for s in queries))
        else:
            # 403 在进入会话列表前拒绝，但拒绝审计仍执行 INSERT。503 在会话依赖处停止。
            operations = [s["name"] for s in spans if s["resource"]["service.name"] == iam]
            self.assertFalse(any("AppService." in name for name in operations))
            self.assertEqual(operations.count("INSERT"), 1 if scenario == "denied" else 0)
            if scenario == "outage":
                # 决策先查路由目录版本，再校验会话。依赖故障时没有业务调用。
                self.assertCountEqual(operations, ["http.server", "SELECT", "http.client"])
                one(iam, "SELECT", api)


def request_logs(api, start, service, expected):
    result = api.query(start, {"signal": "logs", "limit": 1000,
                               "filter": {"expression": f"service.name = '{service}'"}})
    logs = [row["data"] for row in result.get("rows") or []]
    found = {log["attributes_string"].get("CorrelationId") for log in logs if log["severity_number"] == 9}
    return logs if expected <= found else None


def waterfall(api, trace):
    result = api.request(f"/api/v4/traces/{trace}/waterfall", {})
    if result["hasMissingSpans"] or result["hasMore"]:
        return None
    return result["spans"]


def metric_labels(api, start, services):
    # 仅查询本轮随机服务。使用实际样本关联时间序列，检查全部指标维度。
    names = ", ".join(f"'{name}'" for name in services)
    sql = f"""
        SELECT DISTINCT series.labels AS dimensions, 1 AS observed
        FROM signoz_metrics.distributed_samples_v4 AS points
        GLOBAL INNER JOIN (
            SELECT fingerprint, labels
            FROM signoz_metrics.distributed_time_series_v4
            WHERE JSONExtractString(labels, 'service.name') IN ({names})
        ) AS series USING fingerprint
        WHERE unix_milli >= $start_timestamp_ms AND unix_milli < $end_timestamp_ms
    """
    return [json.loads(row[0]) for row in api.scalar(sql, start)]
