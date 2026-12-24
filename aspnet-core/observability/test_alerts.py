"""A09 仅使用一次性工作区和本地测试 Webhook。"""
import json
import secrets
import tempfile
import threading
import time
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

from alerts import arguments, install_alerts, install_infrastructure
from dashboards import query
from test_agent import publish as publish_agent, replay
from signoz import isolated_stack, wait_for


def attributes(values):
    return [{"key": key, "value": {"stringValue": value}} for key, value in values.items()]


def send(stack, service, metrics):
    tags = {"service.name": service, "deployment.environment.name": "test", "service.instance.id": "one"}
    stack.send("metrics", {"resourceMetrics": [{"resource": {"attributes": attributes(tags)},
                                                "scopeMetrics": [{"metrics": metrics}]}]})


def counter(name, points, tags):
    return dict(name=name, sum=dict(aggregationTemporality=2, isMonotonic=True, dataPoints=[
        dict(timeUnixNano=str(ts * 10**9), asInt=str(value), attributes=attributes(tags))
        for ts, value in points]))


def webhook(test, run, events):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_POST(self):
            if self.path != "/" + run:
                self.send_error(404)
                return
            payload = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            for alert in payload["alerts"]:
                labels = alert["labels"]
                events.append((labels["alertname"], labels.get("route"), alert["status"]))
                print(time.ctime(), events[-1], flush=True)
            self.send_response(204)
            self.end_headers()

    server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    test.addCleanup(server.server_close)
    test.addCleanup(server.shutdown)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return f"http://host.docker.internal:{server.server_port}/{run}"


class Alerts(unittest.TestCase):
    def test_alerts(self):
        with isolated_stack() as stack:
            account = ("alerts@nexus.test", secrets.token_hex(16) + "Aa8!")
            stack.api.register(*account)
            api = stack.api.login(*account)
            api.apply_retention()
            self.verify(stack, api)
            self.verify_templates(stack, api)
            with tempfile.TemporaryDirectory() as directory:
                self.verify_infra(stack, api, publish_agent(directory))

    def verify(self, stack, api):
        service = "nexus-check-" + secrets.token_hex(6)
        events = []
        url = webhook(self, service, events)
        channel = api.request("/api/v1/channels", dict(name=service, webhook_configs=[
            dict(send_resolved=True, url=url, http_config={})]))
        print(time.ctime(), service, flush=True)
        rates = {"/low": (1, 0), "/spike": (20, 80), "/edge": (5, 95), "/bad": (6, 94)}
        start = (int(time.time()) // 60 - 9) * 60
        previous = -1

        def publish(recovered=False):
            nonlocal previous
            current = (int(time.time()) - start) // 60
            if current <= previous:
                return
            samples = []
            for route, (failures, successes) in rates.items():
                for result, count in [("error", failures), ("success", successes)]:
                    points = []
                    for minute in range(previous + 1, current + 1):
                        value = (minute + 1) * count
                        if route == "/spike" and result == "error":
                            value = count if minute >= 7 else 0
                        if recovered and route == "/bad" and result == "success":
                            value += minute * 1000
                        points.append((start + minute * 60, value))
                    samples.append(counter("nexus.http.server.requests", points,
                                           {"http.route": route, "nexus.http.result": result}))
            send(stack, service, samples)
            previous = current

        publish()
        rules = install_alerts(api, service, "test", channel["name"], list(rates), enabled={"errors"})
        name = rules["errors"]["alert"]
        wait_for("故障通知", lambda: publish() or events, 210)
        first = (name, "/bad", "firing")
        self.assertEqual(events, [first])
        until = time.monotonic() + 65
        while time.monotonic() < until:
            publish()
            time.sleep(3)
        self.assertEqual(events, [first])
        wait_for("恢复通知", lambda: publish(True) or len(events) > 1, 710)
        self.assertEqual(events, [first, (name, "/bad", "resolved")])

    def verify_templates(self, stack, api):
        service = "nexus-alert-" + secrets.token_hex(6)
        url = webhook(self, service, [])
        api.request("/api/v1/channels", dict(name=service, webhook_configs=[
            dict(send_resolved=True, url=url, http_config={})]))
        rules = install_alerts(api, service, "test", service, ["/normal"])
        self.assertEqual(set(rules), {"missing", "errors", "p99", "database", "redis", "cpu", "jobs", "drops"})
        for key, target in dict(missing=0, errors=5, p99=1, database=0, redis=1, cpu=85, jobs=0, drops=0).items():
            item = rules[key]
            self.assertTrue(item["disabled"])
            self.assertEqual(item["state"], "disabled")
            self.assertEqual(item["condition"]["thresholds"]["spec"][0]["target"], target)
        again = install_alerts(api, service, "test", service, ["/normal"])
        self.assertEqual([r["id"] for r in rules.values()], [r["id"] for r in again.values()])
        end = int(time.time()) // 60 * 60
        timestamps = list(range(end - 360, end, 60))

        def read(key, stop=end, saved=rules):
            item = saved[key]
            minutes = int(item["evaluation"]["spec"]["evalWindow"].split("m")[0])
            queries = item["condition"]["compositeQuery"]["queries"]
            payload = dict(schemaVersion="v1", start=(stop - minutes * 60) * 1000, end=stop * 1000,
                           requestType="scalar", compositeQuery=dict(queries=queries),
                           formatOptions=dict(formatTableResultForUI=True, fillGaps=False), noCache=True)
            result = api.request("/api/v5/query_range", payload)["data"]["results"][0]
            return [row[1:] for row in result["data"] or []]

        def counts(step):
            return [(ts, step * n) for n, ts in enumerate(timestamps)]

        def histogram(metric, tags, boundary, slow, total=100):
            points = [dict(timeUnixNano=str(ts * 10**9), count=str(count), sum=n * slow * (boundary + 1),
                           explicitBounds=[boundary], bucketCounts=[str(count - n * slow), str(n * slow)],
                           attributes=attributes(tags)) for n, (ts, count) in enumerate(counts(total))]
            return dict(name=metric, unit="s", histogram=dict(aggregationTemporality=2, dataPoints=points))

        self.assertEqual(read("missing"), [[1]])
        metrics = [
            counter("nexus.job.executions", [(end - 660, 1), (end - 60, 1)],
                    {"nexus.job.name": "RecoveredJob", "nexus.job.result": "failure"}),
            counter("nexus.job.executions", counts(1), {"nexus.job.name": "cleanup", "nexus.job.result": "failure"}),
            counter("nexus.job.executions", counts(3), {"nexus.job.name": "cleanup", "nexus.job.result": "cancelled"}),
            counter("nexus.telemetry.dropped", counts(2), {"signal": "logs"}),
            histogram("nexus.redis.command.duration", {}, 0.1, 2),
            histogram("db.client.operation.duration", {}, 1, 1),
            gauge("process.cpu.utilization", [(ts, 0.9) for ts in timestamps]),
            gauge("nexus.telemetry.queue.size", [(end, 0)], {"signal": "logs"})]
        for route in ["/normal", "/ai", "/export", "probe", "static"]:
            metrics.append(histogram("http.server.request.duration", {"http.route": route}, 2, 3))
        send(stack, service, metrics)
        wait_for("接收时间", lambda: read("missing", int(time.time()) + 2) == [[0]])
        # 模拟平台的延迟评估窗口，心跳始终按实际入库时间检查。
        self.assertEqual(read("missing", end - 120), [[0]])
        for key, expected in dict(p99=[["/normal", 3]], database=[[1]], redis=[[2]], cpu=[["one", 90]],
                                  jobs=[["RecoveredJob", 0], ["cleanup", 1]], drops=[["one", "logs", 2]]).items():
            self.assertCountEqual(read(key), expected, key)
        options = arguments([service + "-adjust", "test", "nexus-test-" + service, "/fast",
                             "--minimum", "10", "--error-percent", "7", "--api-seconds", "5"])
        api.request("/api/v1/channels", dict(name=options.channel, webhook_configs=[
            dict(send_resolved=True, url=url, http_config={})]))
        tuned = install_alerts(api, **vars(options))
        self.assertEqual(tuned["errors"]["condition"]["thresholds"]["spec"][0]["target"], 7)
        send(stack, options.service, [histogram("http.server.request.duration", {"http.route": "/fast"}, 5, 1, 10)])
        wait_for("自定义路由和样本量", lambda: read("p99", saved=tuned) == [["/fast", 10]])
        wait_for("两分钟没有新接收时触发", lambda: read("missing") == [[1]], 150)
        print("八类规则和回查通过", service, end, flush=True)

    def verify_infra(self, stack, api, dll):
        service = "nexus-infra-" + secrets.token_hex(6)
        self.assertEqual(api.retention(), {"metrics": 90, "logs": 14, "traces": 7})
        board = install_infrastructure(api, service)
        start = int(time.time()) - 180
        replay(dll, stack.http, service)

        def rows(title):
            return query(api, board, title, start * 1000, int(time.time() * 1000) + 1000)

        def signals():
            return [r for r in rows("宿主导出与接收") if r[0] == service]

        received = wait_for("导出诊断", signals)
        self.assertEqual({r[3] for r in received}, {"logs", "metrics", "traces"})
        for row in received:
            self.assertGreater(row[4], start * 1000)
            self.assertTrue(0 <= row[5] <= 2048)
            self.assertEqual(row[6:8], [0, 0])
        now = int(time.time())
        tags = {"signal": "traces"}
        send(stack, service + "-failure", [
            gauge("nexus.telemetry.queue.size", [(now, 64)], tags),
            counter("nexus.telemetry.export.failures", [(now, 2)], tags),
            counter("nexus.telemetry.dropped", [(now, 512)], tags),
            gauge("nexus.telemetry.last_success", [(now, now - 30)], tags)])
        wait_for("失败批次和丢弃条数", lambda: any(
            row[0] == service + "-failure" and row[5:] == [64, 2, 512, now - 30]
            for row in rows("宿主导出与接收")))
        collector = wait_for("Collector 自监测", lambda: rows("Collector 资源与传输"))
        self.assertTrue({"otelcol_exporter_queue_size", "otelcol_exporter_send_failed_spans",
                         "otelcol_process_memory_rss", "otelcol_process_cpu_seconds"} <= {r[1] for r in collector})
        for disk, total, free in wait_for("数据盘", lambda: rows("ClickHouse 磁盘（字节）")):
            self.assertGreater(total, free)
            self.assertGreater(free, 0)
        print("基础设施回查", service, received, "磁盘", total, free, flush=True)


def gauge(name, points, tags=None):
    return dict(name=name, gauge=dict(dataPoints=[
        dict(timeUnixNano=str(ts * 10**9), asDouble=value, attributes=attributes(tags or {}))
        for ts, value in points]))
