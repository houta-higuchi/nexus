"""PostgreSQL、Redis 与 AI 表格。"""
from getpass import getpass
import sys

from dashboards import install
from signoz import Api


def cumulative(metrics, groups, *, average=False):
    delta = "if(reading < previous, reading, reading - previous)"
    values = f"sum({delta}) AS observations"
    if average:
        values = f"""sumIf({delta}, endsWith(metric_name, '.count')) AS observations,
               sumIf({delta}, endsWith(metric_name, '.sum')) / nullIf(observations, 0) AS mean"""
    # 每个指纹包含实例和维度。先去掉同一时刻的重发，按实例算增量，再合并。
    names = ", ".join(repr(m) for m in metrics)
    fields = []
    for alias, key in groups.items():
        expression = f"JSONExtractString(tags, '{key}')"
        if key == "nexus.ai.token.type":
            expression = f"if(metric_name = 'nexus.ai.usage.unknown', 'unknown_attempts', {expression})"
        fields.append(f"{expression} AS {alias}")
    return f"""
        WITH readings AS (
            SELECT fingerprint, metric_name, unix_milli, max(value) AS reading
            FROM signoz_metrics.distributed_samples_v4
            WHERE metric_name IN ({names})
              AND unix_milli >= $start_timestamp_ms - 300000 AND unix_milli < $end_timestamp_ms
            GROUP BY fingerprint, metric_name, unix_milli
        ), differences AS (
            SELECT *, lagInFrame(reading) OVER (PARTITION BY fingerprint ORDER BY unix_milli) AS previous
            FROM readings
        )
        SELECT JSONExtractString(tags, 'service.name') AS service, {", ".join(fields)},
               {values}
        FROM differences GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS tags FROM signoz_metrics.distributed_time_series_v4
            WHERE metric_name IN ({names}) GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE unix_milli >= $start_timestamp_ms
        GROUP BY service, {", ".join(groups)}"""


def sample_cost(api):
    # 只解释合成模型已约定的定价方式。无匹配价格时保留未知，不自行建规则。
    rules = api.request("/api/v1/llm_pricing_rules?limit=100")["items"] or []
    cost = "'unknown'"
    for rule in rules:
        if (rule["provider"] == "nexus.synthetic" and rule["modelName"] == "nexus-chat" and rule["enabled"]
                and rule["unit"] == "per_million_tokens" and (rule["pricing"].get("cache") or {}).get("mode") == "subtract"):
            price = rule["pricing"]
            cost = f"""if(known > 0 AND provider = 'nexus.synthetic' AND model = 'nexus-chat',
                 toString(sumIf((inputs - cached) * {float(price['input'])} + cached * {float(price['cache']['read'])}
                         + outputs * {float(price['output'])}, usable) / 1000000), 'unknown')"""
            break
    return f"""
        SELECT service, agent, model, version, countIf(usable) AS known, countIf(NOT usable) AS missing,
               provider, {cost} AS sample_usd
        FROM (
            SELECT DISTINCT trace_id, span_id, resources_string['service.name'] AS service,
                   attributes_string['gen_ai.agent.name'] AS agent,
                   attributes_string['gen_ai.request.model'] AS model,
                   attributes_string['gen_ai.response.model'] AS version,
                   attributes_string['gen_ai.provider.name'] AS provider,
                   attributes_number['gen_ai.usage.input_tokens'] AS inputs,
                   attributes_number['gen_ai.usage.cache_read.input_tokens'] AS cached,
                   attributes_number['gen_ai.usage.output_tokens'] AS outputs,
                   attributes_string['nexus.ai.usage'] = 'known'
                      AND mapContains(attributes_number, 'gen_ai.usage.input_tokens')
                      AND mapContains(attributes_number, 'gen_ai.usage.cache_read.input_tokens')
                      AND mapContains(attributes_number, 'gen_ai.usage.output_tokens') AS usable
            FROM signoz_traces.distributed_signoz_index_v3
            WHERE timestamp >= fromUnixTimestamp64Milli($start_timestamp_ms)
              AND timestamp < fromUnixTimestamp64Milli($end_timestamp_ms)
              AND attributes_string['gen_ai.operation.name'] = 'chat'
        ) AS attempts
        GROUP BY service, agent, model, provider, version"""


def agent_panels(api):
    dimensions = dict(agent="gen_ai.agent.name", model="gen_ai.request.model")
    outcomes = dict(**dimensions, outcome="nexus.ai.outcome")
    return {
        "执行次数与平均轮数": distribution("nexus.ai.agent.iterations", outcomes),
        "决策轮数累计分布": cumulative(["nexus.ai.agent.iterations.bucket"], dict(**outcomes, boundary="le")),
        "尝试、重试和工具调用": cumulative(
            ["nexus.ai.model.attempts", "nexus.ai.model.retries", "nexus.ai.tool.calls"],
            dict(**dimensions, counter="__name__", tool="gen_ai.tool.name")),
        "首 Token 耗时（秒）": distribution("nexus.ai.model.first_token", dimensions),
        "检索耗时（秒）": distribution("nexus.ai.operation.duration", dict(**dimensions, operation="gen_ai.operation.name"))
                         + " AND operation = 'retrieval'",
        "检索候选数": distribution("nexus.ai.retrieval.candidates", dimensions),
        "全量 Token 和未知尝试": cumulative(["nexus.ai.tokens", "nexus.ai.usage.unknown"],
                                       dict(**dimensions, category="nexus.ai.token.type")),
        "追踪样本 · 已知用量估算（美元）": sample_cost(api),
    }


def postgres_panels():
    return {
        "命令次数与平均耗时（秒）": distribution(
            "db.client.operation.duration",
            dict(operation="db.operation.name", result="nexus.db.result", error="nexus.db.error")),
        "SQL 样本 · 按最慢耗时排序（秒）": """
        SELECT resources_string['service.name'] AS service, attributes_string['db.operation.name'] AS operation,
               attributes_string['db.query.text'] AS template, attributes_string['db.query.fingerprint'] AS fingerprint,
               attributes_string['nexus.db.result'] AS result, attributes_string['nexus.db.error'] AS error,
               uniqExact(trace_id, span_id) AS executions, max(duration_nano) / 1e9 AS max_seconds
        FROM signoz_traces.distributed_signoz_index_v3
        WHERE timestamp >= fromUnixTimestamp64Milli($start_timestamp_ms)
          AND timestamp < fromUnixTimestamp64Milli($end_timestamp_ms)
          AND attributes_string['nexus.db.result'] IN ('success', 'failure')
        GROUP BY service, operation, template, fingerprint, result, error
        ORDER BY max_seconds DESC"""
    }


def distribution(metric, groups):
    return cumulative([metric + ".count", metric + ".sum"], groups, average=True) + " HAVING observations > 0"


def redis_panels():
    return {
        "缓存读取": cumulative(["nexus.redis.cache.lookups"], dict(result="nexus.redis.cache.result")),
        "命令耗时（秒）": distribution("nexus.redis.command.duration",
                                 dict(command="nexus.redis.command", result="nexus.redis.result")),
        "连接耗时（秒）": distribution("nexus.redis.connection.duration", dict(result="nexus.redis.result")),
    }


def install_dependencies(api, suffix=""):
    panels = {"PostgreSQL": postgres_panels(), "Redis": redis_panels(), "AI": agent_panels(api)}
    return {name: install(api, f"Nexus · {name} v1{suffix}", widgets) for name, widgets in panels.items()}


if __name__ == "__main__":
    client = Api(int(sys.argv[1]) if len(sys.argv) > 1 else 8080)
    admin = client.login(input("管理员邮箱 "), getpass("管理员密码 "))
    for board in install_dependencies(admin).values():
        print(board["title"], len(board["widgets"]))
