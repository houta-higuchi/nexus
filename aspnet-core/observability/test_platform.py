"""隔离工作区端到端验收，仅创建和清理本次随机项目。"""
import secrets
import time
import unittest
from urllib.error import HTTPError

from signoz import isolated_stack, wait_for


class Platform(unittest.TestCase):
    def test_signoz(self):
        with isolated_stack() as stack:
            api = stack.api
            with self.assertRaises(HTTPError) as denied:
                api.request("/api/v5/query_range", {})
            self.assertIn(denied.exception.code, [401, 403])
            accounts = [(f"admin{i}@nexus.test", secrets.token_hex(16) + "Aa8!") for i in range(2)]
            api.register(*accounts[0])
            first = api.login(*accounts[0])
            first.invite(*accounts[1])
            admins = [first, api.login(*accounts[1])]
            self.assertEqual(admins[0].org_id, admins[1].org_id)
            self.assertTrue(admins[0].token != admins[1].token)
            assets = []
            for admin in admins:
                name = "nexus-test-" + secrets.token_hex(6)
                dashboard = admin.request("/api/v1/dashboards", {"title": name, "version": "v5"})
                rule = admin.request("/api/v1/rules", alert_rule(name))
                assets.append((name, dashboard["id"], rule["id"]))
            print("两个独立管理员已登录同一工作区并分别创建面板和告警", flush=True)

            run = secrets.token_hex(8)
            services = [f"nexus-{role}-{run}" for role in ("api", "gateway")]
            start = int(time.time() * 1000) - 90000
            samples = [send_sample(stack, service, value) for value, service in enumerate(services, 31)]
            print(f"回查 {services}，起始毫秒 {start}", flush=True)
            for admin in admins:
                wait_for("三类信号回查超时", lambda: received(admin, start, samples))
            print("两个账号均可查询两个服务的追踪、日志和指标", flush=True)

            first.apply_retention()
            stack.restart()
            for account in accounts:
                admin = stack.api.login(*account)
                self.assertEqual(admin.org_id, first.org_id)
                for name, dashboard, rule in assets:
                    self.assertEqual(admin.request(f"/api/v1/dashboards/{dashboard}")["data"]["title"], name)
                    self.assertEqual(admin.request(f"/api/v1/rules/{rule}")["alert"], name)
                self.assertEqual(admin.retention(), {"metrics": 90, "logs": 14, "traces": 7})
            print("重建后账号、面板和规则仍存在，指标、日志、追踪分别保留 90、14、7 天", flush=True)


def alert_rule(name):
    return {
        "alert": name, "ruleType": "threshold_rule", "alertType": "TRACES_BASED_ALERT",
        "version": "v5", "schemaVersion": "v2alpha1", "disabled": True,
        "condition": {
            "thresholds": {"kind": "basic", "spec": [
                {"name": "critical", "target": 5, "matchType": "3", "op": "1",
                 "channels": [], "targetUnit": "s"}]},
            "compositeQuery": {
                "queryType": "builder", "unit": "ns", "panelType": "graph",
                "queries": [{"type": "builder_query", "spec": {
                    "name": "A", "signal": "traces",
                    "aggregations": [{"expression": "p90(duration_nano)"}]}}]},
            "selectedQueryName": "A"},
        "evaluation": {"kind": "rolling", "spec": {"evalWindow": "5m0s", "frequency": "1m0s"}},
        "labels": {}, "annotations": {"summary": name},
        "notificationSettings": {"groupBy": [], "usePolicy": True,
                                 "renotify": {"enabled": False, "interval": "30m", "alertStates": []}}}


def send_sample(stack, service, value):
    trace_id, span_id = secrets.token_hex(16), secrets.token_hex(8)
    now = time.time_ns() - 30_000_000_000
    resource = {"attributes": [{"key": "service.name", "value": {"stringValue": service}},
                               {"key": "service.namespace", "value": {"stringValue": "nexus"}}]}
    span = {"name": "http.server", "traceId": trace_id, "spanId": span_id, "kind": 2,
            "startTimeUnixNano": str(now - 1_000_000), "endTimeUnixNano": str(now)}
    log = {"timeUnixNano": str(now), "traceId": trace_id, "spanId": span_id, "severityNumber": 9,
           "body": {"stringValue": "Redis connection established"}}
    metric = {"name": "nexus.probe", "unit": "1",
              "gauge": {"dataPoints": [{"timeUnixNano": str(now), "asDouble": value}]}}
    stack.send("traces", {"resourceSpans": [{"resource": resource, "scopeSpans": [{"spans": [span]}]}]})
    stack.send("logs", {"resourceLogs": [{"resource": resource, "scopeLogs": [{"logRecords": [log]}]}]})
    stack.send("metrics", {"resourceMetrics": [{"resource": resource, "scopeMetrics": [{"metrics": [metric]}]}]})
    return service, trace_id, value


def received(api, start, samples):
    for service, trace, value in samples:
        for signal in ("logs", "traces"):
            result = api.query(start, {"signal": signal, "limit": 10,
                                       "filter": {"expression": f"trace_id = '{trace}'"}})
            rows = [row["data"] for row in result.get("rows") or []]
            if signal == "logs":
                if not any(row["resources_string"]["service.name"] == service and
                           row["body"] == "Redis connection established" and row["trace_id"] == trace for row in rows):
                    return False
            elif not any(row["service.name"] == service and row["name"] == "http.server" and
                         row["trace_id"] == trace for row in rows):
                return False
        result = api.query(start, {
            "signal": "metrics", "stepInterval": 15,
            "aggregations": [{"metricName": "nexus.probe", "timeAggregation": "max", "spaceAggregation": "max"}],
            "groupBy": [{"name": "service.name", "fieldDataType": "string", "fieldContext": "resource"}]})
        if not any(any(label["key"]["name"] == "service.name" and label["value"] == service
                       for label in series["labels"]) and any(point["value"] == value for point in series["values"])
                   for group in result.get("aggregations") or [] for series in group.get("series") or []):
            return False
    return True
