"""Nexus 服务、HTTP 和进程视图。"""
from getpass import getpass
import sys

from dashboards import install
from dependency_dashboards import cumulative, distribution
from http_metrics import BOUNDS
from signoz import Api

HTTP_SPANS = """
    SELECT DISTINCT resources_string['deployment.environment.name'] AS environment,
           resources_string['service.name'] AS service, resources_string['service.instance.id'] AS instance,
           attributes_number['http.response.status_code'] AS code,
           trace_id, span_id, parent_span_id, name, duration_nano, has_error, timestamp
    FROM signoz_traces.distributed_signoz_index_v3
    WHERE timestamp >= fromUnixTimestamp64Milli($start_timestamp_ms)
      AND timestamp < fromUnixTimestamp64Milli($end_timestamp_ms)
      AND startsWith(name, 'http.')"""


def topology():
    return {
        "追踪样本 · HTTP 上下游": f"""
        WITH spans AS ({HTTP_SPANS})
        SELECT child.environment AS environment, caller.service AS upstream, child.service AS downstream,
               caller.name AS operation, count() AS calls, avg(child.duration_nano) / 1e9 AS mean_seconds,
               countIf(child.has_error) / calls AS error_rate
        FROM spans AS child INNER JOIN spans AS caller
          ON child.trace_id = caller.trace_id AND child.parent_span_id = caller.span_id
         AND child.environment = caller.environment
        WHERE child.name = 'http.server' AND caller.name != 'http.server'
        GROUP BY environment, upstream, downstream, operation""",
        "追踪样本 · 最慢入口（秒）": f"""
        SELECT environment, service, instance, route, code, duration_nano / 1e9 AS seconds, trace_id, spans.timestamp AS started
        FROM ({HTTP_SPANS}) AS spans LEFT JOIN (
            SELECT trace_id, span_id, any(attributes_string['Route']) AS route
            FROM signoz_logs.distributed_logs_v2
            WHERE timestamp >= $start_timestamp_ms * 1000000 AND timestamp < $end_timestamp_ms * 1000000
              AND severity_number = 9 AND attributes_string['Route'] != ''
            GROUP BY trace_id, span_id
        ) AS summaries USING (trace_id, span_id)
        WHERE name = 'http.server'
        ORDER BY seconds DESC LIMIT 100 BY environment, service"""
    }


ENVIRONMENT = dict(environment="deployment.environment.name")
RESOURCE = dict(**ENVIRONMENT, instance="service.instance.id")
ROUTE = dict(method="http.request.method", route="http.route")


def traffic(*, business=False):
    fields = dict(**ENVIRONMENT, result="nexus.http.result")
    if business:
        fields.update(ROUTE)
    source = cumulative(["nexus.http.server.requests"], fields)
    dimensions = "service, environment" + (", method, route" if business else "")
    condition = "WHERE route NOT IN ('static', 'probe')" if business else ""
    return f"""
        SELECT {dimensions}, sum(observations) AS requests,
               requests * 1000 / ($end_timestamp_ms - $start_timestamp_ms) AS qps,
               sumIf(observations, result = 'error') / nullIf(requests, 0) AS error_rate
        FROM ({source}) AS outcomes {condition} GROUP BY {dimensions} HAVING requests > 0"""


def overview():
    outcomes = cumulative(["nexus.http.server.requests"], dict(**ENVIRONMENT, result="nexus.http.result"))
    calls = cumulative(["nexus.http.client.requests"], dict(
        **ENVIRONMENT, operation="nexus.http.operation", result="nexus.http.result"))
    return {
        "全站流量": traffic(),
        "入口结果": outcomes + " HAVING observations > 0",
        "出站结果": calls + " HAVING observations > 0"
    }


def latency():
    duration = "http.server.request.duration"
    readings = cumulative([duration + part for part in (".count", ".sum", ".bucket")],
                          dict(**ENVIRONMENT, **ROUTE, instrument="__name__", boundary="le"))
    # SigNoz 已按上界累计。同一模板的合并桶按上界排序，首桶从零开始插值。
    # 超出最后一个有限上界时返回 NULL，避免把长尾截断到 60 秒。
    return f"""
        WITH aggregate AS (
            SELECT service, environment, method, route,
                   sumIf(observations, endsWith(instrument, '.count')) AS samples,
                   sumIf(observations, endsWith(instrument, '.sum')) * 1000 / nullIf(samples, 0) AS mean_ms,
                   sumIf(observations, boundary = '+Inf') AS total,
                   sumIf(observations, boundary = '0.5') AS within_500ms,
                   arraySort(groupArrayIf((toFloat64OrZero(boundary), observations),
                       boundary NOT IN ('', '+Inf'))) AS buckets
            FROM ({readings}) AS readings WHERE route NOT IN ('static', 'probe')
            GROUP BY service, environment, method, route
            HAVING samples > 0 AND total = samples AND arrayMap(b -> b.1, buckets) = {list(BOUNDS)}
        ), estimates AS (
            SELECT *, arrayPushFront(buckets, (toFloat64(0), toFloat64(0))) AS points,
                   [.50, .90, .95, .99] AS percentiles,
                   arrayMap(p -> arrayFirstIndex(b -> b.2 >= samples * p, buckets), percentiles) AS indices,
                   arrayMap((idx, p) -> if(idx = 0, NULL, 1000 * (points[idx].1 +
                       (points[idx+1].1 - points[idx].1) * (samples * p - points[idx].2)
                       / nullIf(points[idx+1].2 - points[idx].2, 0))), indices, percentiles) AS ms
            FROM aggregate
        )
        SELECT service, environment, method, route, samples, within_500ms, mean_ms,
               ms[1] AS p50_ms, ms[2] AS p90_ms, ms[3] AS p95_ms, ms[4] AS p99_ms
        FROM estimates"""


def performance():
    return {
        "业务接口流量": traffic(business=True),
        "业务接口耗时（毫秒）": latency(),
        "按实例回查": cumulative(["nexus.http.server.requests"], dict(
            **RESOURCE, **ROUTE, result="nexus.http.result")) + " HAVING observations > 0"
    }


def gauges(metrics, *, job=False):
    names = ", ".join(repr(m) for m in metrics)
    category = "JSONExtractString(tags, 'nexus.job.name') AS job" if job else "metric_name AS metric"
    return f"""
        SELECT JSONExtractString(tags, 'service.name') AS service,
               JSONExtractString(tags, 'deployment.environment.name') AS environment,
               JSONExtractString(tags, 'service.instance.id') AS instance,
               {category}, argMax(value, unix_milli) AS latest,
               fromUnixTimestamp64Milli(max(unix_milli)) AS observed_at
        FROM signoz_metrics.distributed_samples_v4 GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS tags FROM signoz_metrics.distributed_time_series_v4
            WHERE metric_name IN ({names}) GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE metric_name IN ({names}) AND unix_milli >= $start_timestamp_ms AND unix_milli < $end_timestamp_ms
        GROUP BY service, environment, instance, {"job" if job else "metric"}"""


def workers():
    return {
        "执行次数与平均耗时（秒）": distribution("nexus.job.duration", dict(
            **RESOURCE, job="nexus.job.name", result="nexus.job.result")),
        "最近执行（Unix 秒）": gauges(["nexus.job.last_execution"], job=True),
        "追踪样本 · 最近结果": """
        SELECT resources_string['service.name'] AS service, resources_string['deployment.environment.name'] AS environment,
               resources_string['service.instance.id'] AS instance, attributes_string['nexus.job.name'] AS job,
               argMax(attributes_string['nexus.job.result'], timestamp) AS result, max(timestamp) AS started
        FROM signoz_traces.distributed_signoz_index_v3
        WHERE timestamp >= fromUnixTimestamp64Milli($start_timestamp_ms)
          AND timestamp < fromUnixTimestamp64Milli($end_timestamp_ms) AND name = 'worker.run'
        GROUP BY service, environment, instance, job"""
    }


def runtime():
    return {"实例最近采样": gauges(["process.cpu.utilization", "process.memory.usage", "nexus.runtime.gc.heap.size",
                                "nexus.runtime.gc.collections", "dotnet.thread_pool.thread.count"])}


def install_services(api, suffix=""):
    panels = {"总览": overview(), "服务性能": performance(), "依赖拓扑": topology(),
              "后台任务": workers(), "运行时": runtime()}
    return {name: install(api, f"Nexus · {name} v1{suffix}", widgets) for name, widgets in panels.items()}


if __name__ == "__main__":
    client = Api(int(sys.argv[1]) if len(sys.argv) > 1 else 8080)
    admin = client.login(input("管理员邮箱 "), getpass("管理员密码 "))
    for board in install_services(admin).values():
        print(board["title"], len(board["widgets"]))
