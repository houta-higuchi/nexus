"""SigNoz v0.128 Nexus 告警模板。"""
import argparse
from getpass import getpass
import json
import re
from urllib.request import Request

from dashboards import install
from signoz import Api, LOCAL


def literal(text):
    if not re.fullmatch(r"[\w ./{}:*?-]+", text):
        raise ValueError("名称或路由模板包含无效字符")
    return "'" + text + "'"


def changes(metric, scope, fields):
    dimensions = ", ".join(f"JSONExtractString(tags, '{key}') AS {name}" for name, key in fields.items())
    return f"""
        WITH readings AS (
            SELECT fingerprint, unix_milli, max(value) AS reading
            FROM signoz_metrics.distributed_samples_v4
            WHERE metric_name = '{metric}'
              AND unix_milli >= $start_timestamp_ms - 300000 AND unix_milli < $end_timestamp_ms
            GROUP BY fingerprint, unix_milli
        ), differences AS (
            SELECT *, lagInFrame(reading) OVER (PARTITION BY fingerprint ORDER BY unix_milli) AS previous
            FROM readings
        )
        SELECT intDiv(unix_milli, 60000) AS minute_id, {dimensions},
               if(reading < previous, reading, reading - previous) AS delta
        FROM differences GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS tags FROM signoz_metrics.distributed_time_series_v4
            WHERE metric_name = '{metric}' AND {scope} GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE unix_milli >= $start_timestamp_ms"""


def sustained(source, group, minutes):
    return f"""
        SELECT {END}, {group}, min(level) AS value
        FROM ({source}) AS levels GROUP BY {group} HAVING count() = {minutes}"""


def rule(name, channel, sql, threshold, minutes, disabled):
    query = {"type": "clickhouse_sql", "spec": {"name": "A", "query": sql}}
    return {
        "alert": name, "ruleType": "threshold_rule", "alertType": "METRIC_BASED_ALERT",
        "version": "v5", "schemaVersion": "v2alpha1", "disabled": disabled,
        "condition": {
            "thresholds": {"kind": "basic", "spec": [
                {"name": "critical", "target": threshold, "matchType": "1", "op": "1",
                 "channels": [channel]}]},
            "compositeQuery": {"queryType": "clickhouse_sql", "panelType": "graph", "queries": [query]},
            "selectedQueryName": "A"},
        "evaluation": {"kind": "rolling", "spec": {"evalWindow": f"{minutes}m0s", "frequency": "15s"}},
        "labels": {}, "annotations": {"summary": name + " {{$value}} > {{$threshold}}"},
        "notificationSettings": {"groupBy": [], "usePolicy": False,
                                 "renotify": {"enabled": False, "interval": "30m", "alertStates": []}}}


END = "toDateTime(intDiv($end_timestamp_ms, 1000) - 1) AS ts"


def tail(metric, scope, boundary, minimum, routes=None):
    dimensions = dict(boundary="le")
    group = condition = ""
    if routes:
        dimensions["route"] = "http.route"
        group = ", route"
        condition = f"WHERE route IN ({', '.join(map(literal, routes))})"
    buckets = changes(metric + ".bucket", scope, dimensions)
    # P99 > 已发布桶上界，等价于超过该上界的请求多于 1%。先合并各实例增量。
    return f"""
        SELECT minute_id{group}, sumIf(delta, boundary = '+Inf') AS samples,
               samples - sumIf(delta, boundary = '{boundary}') AS slow,
               100 * slow / nullIf(samples, 0) AS level
        FROM ({buckets}) AS buckets {condition}
        GROUP BY minute_id{group}
        HAVING samples >= {minimum} AND countIf(boundary = '{boundary}') > 0"""


def templates(service, environment, routes, minimum=20, minutes=5, api_seconds=2,
              database_seconds=1, redis_seconds=0.1, cpu_percent=85, error_percent=5):
    if not routes or any(route in ("static", "probe", "unmatched") for route in routes):
        raise ValueError("需要明确指定普通 API 路由模板")
    if not all(type(n) is int and n > 0 for n in (minutes, minimum)):
        raise ValueError("持续分钟数和每分钟最小样本数应为正整数")
    if not (0 < cpu_percent <= 100 and 0 < error_percent <= 100):
        raise ValueError("百分比超出范围")
    if (api_seconds not in (.1, .25, .5, 1, 2, 5, 10, 30, 60)
            or database_seconds not in (.1, .25, .5, 1, 2, 5, 10)
            or redis_seconds not in (.01, .025, .05, .1, .25, .5, 1, 2, 5)):
        raise ValueError("阈值需要对应显式桶上界")
    scope = (f"JSONExtractString(labels, 'service.name') = {literal(service)} AND "
             f"JSONExtractString(labels, 'deployment.environment.name') = {literal(environment)}")
    requests = changes("nexus.http.server.requests", scope, dict(route="http.route", result="nexus.http.result"))
    errors = f"""
        SELECT minute_id, route, sumIf(delta, result = 'error') * 100 / nullIf(sum(delta), 0) AS level
        FROM ({requests}) AS calls WHERE route NOT IN ('static','probe')
        GROUP BY minute_id, route HAVING sum(delta) >= {minimum}"""
    latency = tail("http.server.request.duration", scope, f"{api_seconds:g}", minimum, routes)
    redis = tail("nexus.redis.command.duration", scope, f"{redis_seconds:g}", minimum)
    database = tail("db.client.operation.duration", scope, f"{database_seconds:g}", 1)
    cpu = f"""
        SELECT intDiv(unix_milli, 60000) AS minute_id, JSONExtractString(tags, 'service.instance.id') AS instance,
               min(value) * 100 AS level
        FROM signoz_metrics.distributed_samples_v4 GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS tags FROM signoz_metrics.distributed_time_series_v4
            WHERE metric_name = 'process.cpu.utilization' AND {scope} GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE metric_name = 'process.cpu.utilization' AND unix_milli >= $start_timestamp_ms
          AND unix_milli < $end_timestamp_ms GROUP BY minute_id, instance"""
    jobs = changes("nexus.job.executions", scope, dict(job="nexus.job.name", result="nexus.job.result"))
    dropped = changes("nexus.telemetry.dropped", scope, dict(instance="service.instance.id", signal="signal"))
    drops = f"""
        SELECT minute_id, instance, signal, sum(delta) AS level FROM ({dropped}) AS events
        GROUP BY minute_id, instance, signal"""
    # Ruler 默认延迟两分钟评估。中断检测以数据库时钟和接收时间为准。
    missing = f"""
        SELECT {END}, toFloat64(count() = 0) AS value FROM signoz_metrics.distributed_samples_v4
        WHERE metric_name = 'nexus.telemetry.queue.size'
          AND inserted_at_unix_milli >= toUnixTimestamp64Milli(now64(3)) - 120000
          AND fingerprint GLOBAL IN (SELECT fingerprint FROM signoz_metrics.distributed_time_series_v4
              WHERE metric_name = 'nexus.telemetry.queue.size' AND {scope})"""
    return {
        "missing": (missing, 0, 2),
        "errors": (sustained(errors, "route", minutes), error_percent, minutes),
        "p99": (sustained(latency, "route", minutes), 1, minutes),
        "database": (f"SELECT {END}, sum(slow) AS value FROM ({database}) AS commands", 0, 1),
        "redis": (f"SELECT {END}, level AS value FROM ({redis}) AS commands", 1, 1),
        "cpu": (sustained(cpu, "instance", minutes), cpu_percent, minutes),
        "jobs": (f"SELECT {END}, job, sumIf(delta, result = 'failure') AS value FROM ({jobs}) AS runs GROUP BY job", 0, 1),
        "drops": (sustained(drops, "instance, signal", minutes), 0, minutes),
    }


def install_alerts(api, service, environment, channel, routes, *, enabled=(), **options):
    channels = [row for row in api.request("/api/v1/channels")
                if row["name"] == channel and row["type"] == "webhook"]
    if len(channels) != 1 or not all(config["send_resolved"] for config in
                                     json.loads(channels[0]["data"])["webhook_configs"]):
        raise ValueError("需要唯一的隔离 Webhook 渠道并启用恢复通知")
    existing = api.request("/api/v1/rules")["rules"] or []
    saved = {}
    for key, (sql, threshold, minutes) in templates(service, environment, routes, **options).items():
        name = f"Nexus {environment} {service} {key} v1"
        spec = rule(name, channel, sql, threshold, minutes, key not in enabled)
        matches = [row for row in existing if row["alert"] == name]
        if not matches:
            # 此版 POST 即使 disabled=true 也可能调度，使用隔离渠道和恒低于阈值的占位查询。
            draft = rule(name, channel, f"SELECT {END}, toFloat64(0) AS value", 1, minutes, True)
            created = api.request("/api/v1/rules", draft)
            request = Request(api.url + "/api/v1/rules/" + created["id"], json.dumps(spec).encode(),
                              {"Content-Type": "application/json", "Authorization": "Bearer " + api.token},
                              method="PATCH")
            with LOCAL.open(request, timeout=20):
                pass
            matches = [created]
        created, = matches
        item = api.request("/api/v1/rules/" + created["id"])
        condition = item["condition"]
        limit, = condition["thresholds"]["spec"]
        query, = condition["compositeQuery"]["queries"]
        settings = item["notificationSettings"]
        if (item["alert"] != name or item["disabled"] != spec["disabled"]
                or (item["disabled"] and item["state"] != "disabled")
                or item["evaluation"] != spec["evaluation"] or query["spec"]["query"] != sql
                or query["spec"]["disabled"] or limit["channels"] != [channel]
                or limit["target"] != threshold or limit["op"] != "1" or limit["matchType"] != "1"
                or settings.get("usePolicy") or settings["renotify"]["enabled"]):
            raise ValueError(f"告警配置不同，请核对 {name}")
        saved[key] = item
    return saved


def install_infrastructure(api, suffix=""):
    source = """
        FROM signoz_metrics.distributed_samples_v4 GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS tags FROM signoz_metrics.distributed_time_series_v4
            WHERE {metrics} GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE {metrics} AND inserted_at_unix_milli >= $start_timestamp_ms
          AND inserted_at_unix_milli < $end_timestamp_ms"""
    host = source.format(metrics="startsWith(metric_name, 'nexus.telemetry.')")
    collector = source.format(metrics="""(metric_name IN ('otelcol_process_memory_rss','otelcol_process_cpu_seconds',
            'otelcol_exporter_queue_size','otelcol_exporter_queue_capacity') OR
            startsWith(metric_name, 'otelcol_exporter_send_failed_') OR
            startsWith(metric_name, 'otelcol_receiver_refused_'))""")
    return install(api, "Nexus · 监测基础设施 v1" + suffix, {
        "宿主导出与接收": f"""
            SELECT JSONExtractString(tags, 'service.name') AS service,
                   JSONExtractString(tags, 'deployment.environment.name') AS environment,
                   JSONExtractString(tags, 'service.instance.id') AS instance,
                   JSONExtractString(tags, 'signal') AS signal,
                   max(inserted_at_unix_milli) AS received_ms,
                   argMaxIf(value, unix_milli, metric_name = 'nexus.telemetry.queue.size') AS queued,
                   argMaxIf(value, unix_milli, metric_name = 'nexus.telemetry.export.failures') AS failures,
                   argMaxIf(value, unix_milli, metric_name = 'nexus.telemetry.dropped') AS dropped,
                   argMaxIf(value, unix_milli, metric_name = 'nexus.telemetry.last_success') AS last_success_s
            {host} GROUP BY service, environment, instance, signal""",
        "Collector 资源与传输": f"""
            SELECT JSONExtractString(tags, 'service.instance.id') AS collector, metric_name,
                   JSONExtractString(tags, 'exporter') AS exporter, JSONExtractString(tags, 'data_type') AS data_type,
                   JSONExtractString(tags, 'receiver') AS receiver,
                   argMax(value, unix_milli) AS latest, max(inserted_at_unix_milli) AS received_ms
            {collector} GROUP BY collector, metric_name, exporter, data_type, receiver""",
        "ClickHouse 磁盘（字节）": "SELECT name, total_space, free_space FROM system.disks"
    })


def arguments(argv=None):
    parser = argparse.ArgumentParser(description="在本机 SigNoz 导入停用的 Nexus 告警和监测基础设施仪表盘")
    parser.add_argument("service", help="预期持续上报的服务名")
    parser.add_argument("environment", help="deployment.environment.name")
    parser.add_argument("channel", help="已开启恢复通知的 nexus-test- 前缀隔离 Webhook")
    parser.add_argument("routes", nargs="+", help="普通 API 路由模板白名单")
    parser.add_argument("--minimum", type=int, default=20, help="每分钟最小请求或命令数")
    parser.add_argument("--minutes", type=int, default=5, help="错误率、API 耗时、CPU 和丢弃的持续分钟数")
    parser.add_argument("--api-seconds", type=float, default=2)
    parser.add_argument("--database-seconds", type=float, default=1)
    parser.add_argument("--redis-seconds", type=float, default=0.1)
    parser.add_argument("--cpu-percent", type=float, default=85)
    parser.add_argument("--error-percent", type=float, default=5)
    options = parser.parse_args(argv)
    if not options.channel.startswith("nexus-test-"):
        parser.error("仅允许 nexus-test- 前缀的隔离 Webhook")
    return options


if __name__ == "__main__":
    import os
    options = arguments()
    api = Api(int(os.environ.get("SIGNOZ_PORT", "8080"))).login(input("管理员邮箱 "), getpass("管理员密码 "))
    for alert in install_alerts(api, **vars(options)).values():
        print(alert["alert"], alert["state"])
    print(install_infrastructure(api)["title"])
