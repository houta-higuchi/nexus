"""导入 SigNoz 服务面板并执行保存的查询。"""
import secrets
import tempfile
import time
import unittest
import uuid

from dashboards import query
from service_dashboards import install_services
from signoz import isolated_stack, wait_for
from test_dependency_dashboards import dependencies
from test_iam import publish, replay, waterfall


class ServiceDashboards(unittest.TestCase):
    def test_service_dashboards(self):
        with tempfile.TemporaryDirectory() as directory:
            dll = publish(directory)
            with isolated_stack() as stack:
                account = ("services@nexus.test", secrets.token_hex(16) + "Aa8!")
                stack.api.register(*account)
                api = stack.api.login(*account)
                suffix = "-" + secrets.token_hex(5)
                boards = self.import_boards(api, suffix)
                run = uuid.uuid4().hex
                start = time.time_ns() // 1_000_000
                dependencies(stack.http, run, "BackgroundWorkers", "FullyQualifiedName~Each_run_includes_scope_disposal")
                self.verify_jobs(api, boards, start, time.time_ns() // 1_000_000 + 1000, run)
                start = time.time_ns() // 1_000_000
                dependencies(stack.http, run, "AspNetCore", "FullyQualifiedName~HttpMetricsTests")
                self.verify_http(api, boards, start, time.time_ns() // 1_000_000 + 1000, run)
                start = time.time_ns() // 1_000_000
                replay(dll, stack.http, suffix)
                self.verify_iam(api, boards, start, time.time_ns() // 1_000_000 + 1000, suffix)

    def import_boards(self, api, suffix):
        boards = install_services(api, suffix)
        self.assertEqual(boards, install_services(api, suffix))
        return boards

    def verify_iam(self, api, boards, start, end, suffix):
        gateway, auth, iam = (name + suffix for name in ("nexus-iam-gateway", "nexus-auth-server", "nexus-iam-api"))
        board = boards["依赖拓扑"]

        # 一次冷读目录、五次决策、三次获准的业务请求。
        expected_calls = 1 + 5 + 3

        def edges():
            rows = query(api, board, "追踪样本 · HTTP 上下游", start, end)
            return [row[1:] for row in rows if row[:3] == ["Testing", gateway, iam] and row[4] >= expected_calls]

        edge, = wait_for("网关到 IAM 的代理转发", edges)
        self.assertEqual(edge[:4], [gateway, iam, "http.proxy", expected_calls])
        self.assertGreater(edge[4], 0)
        # SigNoz 的 UI 表格响应将比率保留三位小数。
        self.assertAlmostEqual(edge[5], 1 / expected_calls, places=3)
        rows = query(api, board, "追踪样本 · HTTP 上下游", start, end)
        self.assertIn([iam, auth, "http.client"], [row[1:4] for row in rows])
        samples = query(api, board, "追踪样本 · 最慢入口（秒）", start, end)
        selected = [row for row in samples if row[1] == gateway and row[4] == 503]
        sample, = selected
        self.assertTrue(sample[2])
        self.assertEqual(sample[3], "/api/{**path}")
        self.assertGreater(sample[5], 0)
        trace = wait_for("完整瀑布图", lambda: waterfall(api, sample[6]))
        self.assertTrue(any(s["resource"]["service.name"] == iam and s["has_error"] for s in trace))

        rows = query(api, boards["服务性能"], "业务接口流量", start, end)
        calls, = [row[4:] for row in rows if row[:4] == [gateway, "Testing", "GET", sample[3]]]
        self.assertEqual(calls[0], 5)
        self.assertAlmostEqual(calls[1], 5000 / (end - start), delta=.001)
        self.assertEqual(calls[2], .2)
        instances = query(api, boards["服务性能"], "按实例回查", start, end)
        self.assertIn([gateway, "Testing", sample[2], "GET", sample[3], "error", 1], instances)
        runtime = query(api, boards["运行时"], "实例最近采样", start, end)
        self.assertEqual(len([row for row in runtime if row[:3] == [gateway, "Testing", sample[2]]]), 5)

    def verify_jobs(self, api, boards, start, end, run):
        service = "nexus-worker-" + run

        def read(board, title):
            return [row for row in query(api, boards[board], title, start, end)
                    if row[:2] == [service, "Production"]]

        rows = wait_for("三种执行结果", lambda: read("后台任务", "执行次数与平均耗时（秒）"))
        self.assertCountEqual([row[3:6] for row in rows],
                              [["ProbeJob", result, 1] for result in ("success", "failure", "cancelled")])
        self.assertEqual(next(row[-1] for row in rows if row[4] == "success"), 2)
        instance, = {row[2] for row in rows}
        self.assertTrue(instance)
        last, = read("后台任务", "最近执行（Unix 秒）")
        self.assertEqual(last[2:5], [instance, "ProbeJob", 946857602])
        sample, = wait_for("任务结果", lambda: read("后台任务", "最近结果"))
        self.assertEqual(sample[2:5], [instance, "ProbeJob", "cancelled"])
        runtime = read("运行时", "实例最近采样")
        self.assertEqual({row[2] for row in runtime}, {instance})
        gauges = {row[3]: row[4] for row in runtime}
        self.assertTrue(0 <= gauges["process.cpu.utilization"] <= 1)
        self.assertGreater(gauges["process.memory.usage"], 0)
        self.assertGreater(gauges["nexus.runtime.gc.heap.size"], 0)
        self.assertGreaterEqual(gauges["nexus.runtime.gc.collections"], 0)
        self.assertGreater(gauges["dotnet.thread_pool.thread.count"], 0)

    def verify_http(self, api, boards, start, end, run):
        def read(board, title):
            return [row for row in query(api, boards[board], title, start, end)
                    if row[0].endswith("-" + run)]

        def complete():
            rows = read("总览", "全站流量")
            return rows if len(rows) == 5 and sum(r[2] for r in rows) >= 2023 else None

        totals = wait_for("五个 HTTP 服务", complete)
        services = {row[0]: row[2:] for row in totals}
        api_name = "nexus-iam-api-" + run
        self.assertEqual(services[api_name][0], 15)
        self.assertEqual(services[api_name][-1], .2)
        outbound = read("总览", "出站结果")
        self.assertCountEqual([row[2:] for row in outbound if row[0] == api_name],
                              [["http.logout", "error", 1], ["http.logout", "timeout", 1]])
        outcomes = read("总览", "入口结果")
        self.assertCountEqual([row[2:] for row in outcomes if row[0] == api_name],
                              [[name, 1] for name in ("unauthorized", "forbidden", "not_found", "rate_limited",
                                                     "client_error", "cancelled")] +
                              [["validation", 2], ["error", 3], ["success", 4]])
        metrics = read("服务性能", "业务接口耗时（毫秒）")
        instances = read("服务性能", "按实例回查")
        self.assertFalse(any(row[3] in ("static", "probe") for row in metrics))
        self.assertIn([api_name, "Production", "GET", "/api/users/{id}", 14], [row[:5] for row in metrics])
        for site in ("iam", "file"):
            gateway = f"nexus-{site}-gateway-{run}"
            self.assertEqual(services[gateway][0], 4)
            self.assertIn([gateway, "Production", "GET", "/api/{**path}", 1], [row[:5] for row in metrics])

        def retained_services():
            samples = query(api, boards["依赖拓扑"], "追踪样本 · 最慢入口（秒）", start, end)
            return {r[1] for r in samples if r[1].startswith("nexus-replicas-") and r[1].endswith("-" + run)}

        self.assertEqual(wait_for("保留的 HTTP 追踪", retained_services), {"nexus-replicas-1-" + run})
        for ratio in (1, 0):
            name = f"nexus-replicas-{ratio}-{run}"
            count, qps, rate = services[name]
            self.assertEqual((count, rate), (1000, .02))
            self.assertAlmostEqual(qps, 1_000_000 / (end - start), delta=.001)
            row, = [r[1:] for r in metrics if r[0] == name]
            self.assertEqual(row[:5], ["Production", "GET", "/users/{id}", 1000, 980])
            self.assertEqual(len(row[5:]), 5)
            for value, expected in zip(row[5:], (35.6, 17.653, 23.776, 24.541, 750)):
                self.assertAlmostEqual(value, expected, delta=.001)
            replicas = [r for r in instances if r[0] == name]
            self.assertEqual(len({r[2] for r in replicas}), 2)
            self.assertCountEqual([r[-1] for r in replicas], [980, 20])
