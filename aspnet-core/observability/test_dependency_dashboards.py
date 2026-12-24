"""从真实 SigNoz 回读面板，再执行面板内的查询。"""
import os
import secrets
import subprocess
import tempfile
import time
import unittest
from urllib.parse import urlparse
import uuid

from dashboards import query
from dependency_dashboards import install_dependencies
from signoz import ROOT, isolated_stack, wait_for
from test_agent import model_price, publish, replay


def dependencies(endpoint, run_id, project, tests):
    env = dict(os.environ, DOTNET_PROCESSOR_COUNT="1", NEXUS_TEST_OTLP_PORT=str(urlparse(endpoint).port),
               NEXUS_TEST_OTLP_RUN=run_id)
    subprocess.run(["dotnet", "test", f"framework/test/Nexus.{project}.Tests", "-m:1",
                    "--filter", tests], cwd=ROOT.parent, env=env, timeout=600, check=True)


class DependencyDashboards(unittest.TestCase):
    def test_dependency_dashboards(self):
        with tempfile.TemporaryDirectory() as directory:
            dll = publish(directory)
            with isolated_stack() as stack:
                account = ("dashboards@nexus.test", secrets.token_hex(16) + "Aa8!")
                stack.api.register(*account)
                self.verify(stack.api.login(*account), stack.http, dll)

    def verify(self, api, endpoint, dll):
        run = uuid.uuid4().hex
        service = "nexus-dash-" + run[:10]
        model_price(api)
        start = int(time.time() * 1000) - 30000
        print(f"依赖 {run}，Agent {service}，起始毫秒 {start}", flush=True)
        dependencies(endpoint, run, "Observability", "FullyQualifiedName~Slow_and_failed_queries")
        dependencies(endpoint, run, "Redis", "FullyQualifiedName~Only_ticket|FullyQualifiedName~Connection_failure_command")
        replay(dll, endpoint, service, scenario="child")
        replay(dll, endpoint, service + "-unsampled", ratio=0)
        replay(dll, endpoint, service + "-unknown", scenario="unknown")
        end = int(time.time() * 1000) + 1000
        print(f"结束毫秒 {end}", flush=True)
        boards = self.import_boards(api)
        wait_for("Agent 最后一轮尚未入库", lambda: any(
            row[0] == service + "-unknown"
            for row in query(api, boards["AI"], "全量 Token 和未知尝试", start, end)))
        self.verify_sql(api, boards["PostgreSQL"], start, end, "nexus-pg-" + run)
        self.verify_redis(api, boards["Redis"], start, end, run)
        self.verify_agent(api, boards["AI"], start, end, service)
        self.verify_iterations(api, boards["AI"], start, end, service)
        self.verify_usage(api, boards["AI"], start, end, service)

    def import_boards(self, api):
        suffix = " " + secrets.token_hex(5)
        boards = install_dependencies(api, suffix)
        self.assertEqual(boards, install_dependencies(api, suffix))
        return boards

    def verify_iterations(self, api, board, start, end, service):
        rows = query(api, board, "决策轮数累计分布", start, end)
        counts = {bound: count for name, agent, model, outcome, bound, count in rows
                  if [name, agent, model, outcome] == [service, "knowledge", "nexus-chat", "success"]}
        self.assertEqual((counts["2"], counts["3"], counts["+Inf"]), (0, 1, 1))

    def verify_sql(self, api, board, start, end, service):
        rows = query(api, board, "SQL 样本 · 按最慢耗时排序（秒）", start, end)
        slow, failed = [row[1:] for row in rows if row[0] == service and row[1] == "SELECT"]
        self.assertEqual(slow[:2], ["SELECT", "SELECT PG_SLEEP ( ? )"])
        self.assertRegex(slow[2], "^[0-9a-f]{64}$")
        self.assertEqual(slow[3:6], ["success", "", 1])
        self.assertGreaterEqual(slow[-1], 1)
        self.assertEqual(failed[:6], ["SELECT", "", "", "failure", "data", 1])
        self.assertNotIn("secret-", str(rows))
        metrics = query(api, board, "命令次数与平均耗时（秒）", start, end)
        calls = [row[1:] for row in metrics if row[0] == service]
        self.assertCountEqual([call[:-1] for call in calls], [["SELECT", "success", "", 1],
                              ["INSERT", "success", "", 1], ["SELECT", "failure", "data", 1]])
        self.assertGreaterEqual(next(row[-1] for row in calls if row[:2] == ["SELECT", "success"]), 1)

    def verify_redis(self, api, board, start, end, run):
        ticket, fault = "nexus-ticket-" + run, "nexus-fault-" + run

        def read(title, service):
            rows = query(api, board, title, start, end)
            self.assertNotIn("-marker", str(rows))
            return [row[1:] for row in rows if row[0] == service]

        self.assertCountEqual(read("缓存读取", ticket), [["hit", 1], ["miss", 1]])
        self.assertFalse(read("缓存读取", fault))
        commands = read("命令耗时（秒）", ticket)
        self.assertEqual(sum(count for _, _, count, _ in commands), 9)
        self.assertTrue(all(seconds > 0 for _, _, _, seconds in commands))
        faults = read("命令耗时（秒）", fault)
        self.assertCountEqual([row[:3] for row in faults], [["GET", "timeout", 1], ["SET", "success", 1],
                                                          ["GET", "success", 1], ["SMEMBERS", "failure", 1]])
        connections = read("连接耗时（秒）", fault)
        self.assertCountEqual([row[:2] for row in connections], [["success", 1], ["connection_error", 1]])

    def verify_agent(self, api, board, start, end, service):

        def read(title):
            rows = query(api, board, title, start, end)
            self.assertNotIn("sentinel-", str(rows))
            return [row[1:] for row in rows if row[0] == service]

        self.assertCountEqual(read("执行次数与平均轮数"), [["knowledge", "nexus-chat", "success", 1, 3],
                                                       ["reviewer", "nexus-chat", "success", 1, 1]])
        calls = read("尝试、重试和工具调用")
        self.assertCountEqual([row[2:] for row in calls if row[0] == "knowledge"], [
            ["nexus.ai.model.attempts", "", 4], ["nexus.ai.model.retries", "", 1],
            ["nexus.ai.tool.calls", "lookup", 1], ["nexus.ai.tool.calls", "verify", 1]])
        self.assertIn(["reviewer", "nexus-chat", "nexus.ai.model.attempts", "", 1], calls)
        for title, expected in (("首 Token 耗时（秒）", 3), ("检索耗时（秒）", 1), ("检索候选数", 1)):
            row, = [row for row in read(title) if row[0] == "knowledge"]
            self.assertEqual(row[-2], expected)
            self.assertGreater(row[-1], 0)
            if title == "检索候选数":
                self.assertEqual(row[-1], 5)

    def verify_usage(self, api, board, start, end, service):
        usage = query(api, board, "全量 Token 和未知尝试", start, end)
        costs = query(api, board, "追踪样本 · 已知用量估算（美元）", start, end)
        self.assertNotIn("sentinel-", str((usage, costs)))

        def knowledge(rows, identity):
            return [row[3:] for row in rows if row[:3] == [identity, "knowledge", "nexus-chat"]]

        for identity in (service, service + "-unsampled"):
            self.assertCountEqual(knowledge(usage, identity), [
                ["input", 360], ["output", 90], ["cache_read", 60], ["unknown_attempts", 1]])
        self.assertEqual(knowledge(usage, service + "-unknown"), [["unknown_attempts", 4]])
        self.assertFalse(knowledge(costs, service + "-unsampled"))
        known, = [row for row in knowledge(costs, service) if row[0] == "nexus-chat-v1"]
        self.assertEqual(known[1:3], [3, 0])
        self.assertAlmostEqual(float(known[-1]), 0.00135)
        self.assertTrue(knowledge(costs, service + "-unknown"))
        self.assertEqual(sum(row[2] for row in knowledge(costs, service + "-unknown")), 4)
        self.assertTrue(all(row[-1] == "unknown" for row in knowledge(costs, service + "-unknown")))
