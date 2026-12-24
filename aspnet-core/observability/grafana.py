"""仅在测试侧路由原始 OTLP/HTTP 请求，隔离三个临时存储。"""
import base64
from contextlib import contextmanager
from http.client import HTTPConnection
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import secrets
import subprocess
from threading import Thread
from urllib.parse import urlencode

from signoz import LOCAL, ROOT, request, wait_for


@contextmanager
def isolated_grafana():
    project = "nx" + secrets.token_hex(8)
    cmd = ["docker", "compose", "-p", project, "-f", "grafana.yaml"]
    try:
        subprocess.run([*cmd, "up", "-d"], cwd=ROOT, check=True, timeout=240)
        with Grafana(project) as target:
            yield target
    finally:
        subprocess.run([*cmd, "down", "-v"], cwd=ROOT, check=True, timeout=120)


class Grafana:
    def __init__(self, project):
        def port(service, number):
            cmd = ["docker", "compose", "-p", project, "-f", "grafana.yaml", "port", service, str(number)]
            address = subprocess.check_output(cmd, cwd=ROOT, timeout=45, text=True)
            return int(address.strip().rsplit(":", 1)[1])

        self.tempo = port("tempo", 3200)
        self.loki = port("loki", 3100)
        self.prom = port("prometheus", 9090)
        routes = {"/v1/traces": (port("tempo", 4318), "/v1/traces"),
                  "/v1/logs": (self.loki, "/otlp/v1/logs"),
                  "/v1/metrics": (self.prom, "/api/v1/otlp/v1/metrics")}

        class Router(BaseHTTPRequestHandler):
            def do_POST(self):
                if self.path not in routes:
                    self.send_error(404)
                    return
                port, path = routes[self.path]
                client = HTTPConnection("127.0.0.1", port, timeout=15)
                try:
                    data = self.rfile.read(int(self.headers["Content-Length"]))
                    client.request("POST", path, data, {"Content-Type": "application/x-protobuf"})
                    response = client.getresponse()
                    status = response.status
                    response.read()
                    if 200 <= status < 300:
                        status = 200
                    elif status < 400:
                        status = 502
                    self.send_response(status)
                    self.send_header("Content-Type", "application/x-protobuf")
                    self.send_header("Content-Length", "0")
                    self.end_headers()
                finally:
                    client.close()

            def log_message(self, *args):
                pass

        self.router = ThreadingHTTPServer(("127.0.0.1", 0), Router)
        self.endpoint = f"http://127.0.0.1:{self.router.server_port}"

    def __enter__(self):
        for port, path in [(self.tempo, "/ready"), (self.loki, "/ready"), (self.prom, "/-/ready")]:
            url = f"http://127.0.0.1:{port}{path}"
            wait_for(url, lambda: LOCAL.open(url, timeout=5).read())
        Thread(target=self.router.serve_forever, daemon=True).start()
        return self

    def __exit__(self, *args):
        self.router.shutdown()
        self.router.server_close()

    def logs(self, start, end, service, expected):
        query = {"query": '{service_name="' + service + '"}', "start": start * 10**6,
                 "end": end * 10**6, "limit": 1000}
        records = request(f"http://127.0.0.1:{self.loki}/loki/api/v1/query_range?" + urlencode(query))
        logs = []
        for stream in records["result"]:
            for value in stream["values"]:
                labels = dict(stream["stream"])
                if len(value) == 3:
                    labels.update(value[2])
                logs.append({"resources_string": {"service.name": labels["service_name"],
                                                  "service.instance.id": labels["service_instance_id"]},
                             "trace_id": labels["trace_id"], "span_id": labels["span_id"],
                             "severity_number": int(labels["severity_number"]),
                             "attributes_string": labels,
                             "attributes_number": {"StatusCode": int(labels.get("StatusCode", 0)),
                                                   "ElapsedMs": float(labels.get("ElapsedMs", 0))},
                             "body": value[1]})
        found = {log["attributes_string"].get("CorrelationId") for log in logs if log["severity_number"] == 9}
        return logs if expected <= found else None

    def trace(self, trace):
        def attrs(data):
            result = {}
            for attribute in data.get("attributes", []):
                (kind, value), = attribute["value"].items()
                result[attribute["key"]] = int(value) if kind == "intValue" else value
            return result

        def identifier(data):
            return base64.b64decode(data).hex()

        data = request(f"http://127.0.0.1:{self.tempo}/api/traces/{trace}")
        spans = []
        for batch in data["batches"]:
            for scope in batch["scopeSpans"]:
                for span in scope["spans"]:
                    spans.append({"resource": attrs(batch["resource"]), "name": span["name"],
                                  "trace_id": identifier(span["traceId"]), "span_id": identifier(span["spanId"]),
                                  "parent_span_id": identifier(span.get("parentSpanId", "")),
                                  "duration_nano": int(span["endTimeUnixNano"]) - int(span["startTimeUnixNano"]),
                                  "attributes": attrs(span),
                                  "has_error": span["status"].get("code") == "STATUS_CODE_ERROR"})
        return spans

    def metrics(self, start, end, iam, agent):
        selector = '{service_name=~"' + iam + "|" + agent + '"}'
        query = {"time": end / 1000, "query": f"{selector}[{end-start+1}ms]"}
        response = request(f"http://127.0.0.1:{self.prom}/api/v1/query?" + urlencode(query))
        points = []
        for series in response["result"]:
            labels = series["metric"]
            name = labels["__name__"]
            if name.startswith("http_server_request_duration_seconds_"):
                labels["unit"] = "s"
                name = "http.server.request.duration." + name.split("_")[-1]
            elif name == "nexus_http_server_requests_total":
                name = "nexus.http.server.requests"
            elif name.startswith(("nexus_ai_model_attempts", "nexus_ai_model_retries", "nexus_ai_tool_calls",
                                  "nexus_ai_agent_iterations", "nexus_ai_tokens", "nexus_ai_usage_unknown")):
                name = name.removesuffix("_total").replace("_", ".")
            else:
                continue
            labels["__name__"] = name
            for key in ("service.name", "nexus.http.result", "nexus.ai.token.type"):
                if key.replace(".", "_") in labels:
                    labels[key] = labels.pop(key.replace(".", "_"))
            points.append((labels, max(float(v) for _, v in series["values"])))
        return points
