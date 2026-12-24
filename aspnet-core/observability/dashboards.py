"""SigNoz v0.128 表格面板，使用同一份 SQL 导入和验证。"""
import socket
import uuid

from signoz import wait_for


def install(api, title, panels):
    """panels 为 {面板标题: ClickHouse SQL}。保留人工修改，拒绝同名冲突。"""
    path = "/api/v1/dashboards"
    matches = [d for d in api.request(path) if d["data"]["title"] == title]
    if not matches:
        board = dict(title=title, version="v5", widgets=[], layout=[], variables={}, tags=["nexus"])
        for index, (name, sql) in enumerate(panels.items()):
            key = str(uuid.uuid4())
            board["widgets"].append({
                "id": key, "title": name, "panelTypes": "table", "columnUnits": {}, "thresholds": [],
                "timePreferance": "GLOBAL_TIME", "yAxisUnit": "none", "nullZeroValues": "null",
                "query": {"id": str(uuid.uuid4()), "queryType": "clickhouse_sql",
                          "builder": {"queryData": [], "queryFormulas": []}, "promql": [],
                          "clickhouse_sql": [{"name": "A", "disabled": False, "legend": "", "query": sql}]}})
            board["layout"].append(dict(i=key, x=0, y=index * 5, w=12, h=5))
        matches = [api.request(path, board)]
    entry, = matches
    saved = api.request(path + "/" + entry["id"])["data"]
    widgets = saved["widgets"]
    if (len(widgets) != len(panels) or {w["title"] for w in widgets} != set(panels) or any(
            w["panelTypes"] != "table" or w["query"]["queryType"] != "clickhouse_sql" or
            len(w["query"]["clickhouse_sql"]) != 1 or w["query"]["clickhouse_sql"][0]["disabled"] or
            w["query"]["clickhouse_sql"][0]["query"] != panels.get(w["title"]) for w in widgets)):
        raise ValueError(f"面板内容不一致，请核对 {title}")
    return saved


def query(api, dashboard, panel_title, start_ms, end_ms):
    """执行回读的表格查询，返回按列顺序排列的行。时间为 Unix 毫秒。"""
    widget, = [w for w in dashboard["widgets"] if w["title"] == panel_title]
    spec, = widget["query"]["clickhouse_sql"]
    payload = {
        "schemaVersion": "v1", "start": start_ms, "end": end_ms, "requestType": "scalar",
        "compositeQuery": {"queries": [{"type": "clickhouse_sql", "spec": spec}]},
        "formatOptions": {"formatTableResultForUI": True, "fillGaps": False}, "noCache": True}

    def execute():
        try:
            return api.request("/api/v5/query_range", payload)
        except socket.timeout:
            return None

    result = wait_for(panel_title, execute)
    return result["data"]["results"][0]["data"] or []
