"""本机 SigNoz 社区版 API 和一次性 Compose 项目。仅使用 Python 标准库。"""
from contextlib import contextmanager
from http.client import RemoteDisconnected
import json
import os
from pathlib import Path
import secrets
import subprocess
import tempfile
import time
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode
from urllib.request import ProxyHandler, Request, build_opener

ROOT = Path(__file__).resolve().parent
LOCAL = build_opener(ProxyHandler({}))


def request(url, data=None, token=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    payload = None if data is None else json.dumps(data).encode()
    with LOCAL.open(Request(url, payload, headers), timeout=10) as response:
        result = json.loads(response.read() or b"{}")
        if result.get("status") == "error":
            raise RuntimeError(f"{url} 请求失败")
        return result.get("data", result)


def wait_for(description, check, timeout=120):
    end = time.monotonic() + timeout
    while True:
        try:
            result = check()
            if result:
                return result
        except HTTPError as error:
            if error.code < 500:
                raise
        except (URLError, RemoteDisconnected, ConnectionError, TimeoutError):
            pass
        if time.monotonic() >= end:
            raise TimeoutError(description)
        time.sleep(2)


class Api:
    def __init__(self, port, token=None, org_id=None):
        self.port = port
        self.url = f"http://127.0.0.1:{port}"
        self.token = token
        self.org_id = org_id

    def request(self, path, data=None):
        return request(self.url + path, data, self.token)

    def register(self, email, password):
        self.request("/api/v1/register", dict(name="Admin", orgName="Nexus", email=email, password=password))

    def login(self, email, password):
        params = urlencode(dict(email=email, ref=self.url))
        org = self.request("/api/v2/sessions/context?" + params)["orgs"][0]["id"]
        auth = self.request("/api/v2/sessions/email_password", dict(email=email, password=password, orgId=org))
        return Api(self.port, auth["accessToken"], org)

    def invite(self, email, password):
        invite = self.request("/api/v1/invite", dict(email=email, name="Operator", role="ADMIN"))
        self.request("/api/v1/resetPassword", dict(password=password, token=invite["token"]))

    def retention(self):
        actual = {}
        for signal in ("metrics", "logs", "traces"):
            path = "/api/v2/settings/ttl" if signal == "logs" else f"/api/v1/settings/ttl?type={signal}"
            state = self.request(path)
            if state["status"] == "failed":
                raise RuntimeError(f"{signal} 保留期变更失败")
            if state["status"] == "success":
                actual[signal] = (state["default_ttl_days"] if signal == "logs"
                                  else state[f"{signal}_ttl_duration_hrs"] / 24)
        return actual

    def apply_retention(self):
        target = {"metrics": 90, "logs": 14, "traces": 7}
        current = self.retention()
        for signal, days in target.items():
            if current.get(signal) == days:
                continue
            if signal == "logs":
                self.request("/api/v2/settings/ttl", {"type": signal, "defaultTTLDays": days, "ttlConditions": []})
            else:
                self.request(f"/api/v1/settings/ttl?type={signal}&duration={24 * days}h", {})
        wait_for("保留期未生效", lambda: self.retention() == target, 240)

    def scalar(self, sql, start, end=None):
        response = self.request("/api/v5/query_range", {
            "schemaVersion": "v1", "start": start, "end": end or int(time.time() * 1000), "requestType": "scalar",
            "compositeQuery": {"queries": [{"type": "clickhouse_sql", "spec": {"name": "A", "query": sql}}]},
            "formatOptions": {"formatTableResultForUI": True, "fillGaps": False}, "noCache": True})
        return response["data"]["results"][0]["data"] or []

    def service_rows(self, start, signal, service, limit, end=None):
        """仅用于合成负载。新工作区在首条记录写入前还没有 service.name 字段。"""
        if not self.query(start, {"signal": signal, "limit": 1}, end).get("rows"):
            return []
        result = self.query(start, {"signal": signal, "limit": limit,
                                    "filter": {"expression": f"service.name = '{service}'"}}, end)
        return [row["data"] for row in result.get("rows") or []]

    def query(self, start, spec, end=None):
        """以 Unix 毫秒为起止时间，返回一条 builder 查询的实际结果。"""
        payload = {
            "schemaVersion": "v1", "start": start, "end": end or int(time.time() * 1000),
            "requestType": "time_series" if spec["signal"] == "metrics" else "raw",
            "compositeQuery": {"queries": [{"type": "builder_query", "spec": {"name": "A", **spec}}]},
            "formatOptions": {"formatTableResultForUI": False, "fillGaps": False},
            "noCache": True,
        }
        return self.request("/api/v5/query_range", payload)["data"]["results"][0]


class Stack:
    def __init__(self, directory):
        self.command = ["docker", "compose", "-p", "nx" + secrets.token_hex(8),
                        "-f", "compose.yaml", "--env-file", str(directory / "env")]
        if os.getenv("SIGNOZ_MOUNT_COLLECTOR") == "1":
            self.command += ["-f", "mounted.yaml"]
        self.env = dict(os.environ)
        for key in ["SIGNOZ_DB_PASSWORD", "SIGNOZ_DB_ROOT_PASSWORD", "SIGNOZ_JWT_SECRET", "SIGNOZ_FILES"]:
            self.env.pop(key, None)
        for key in ["SIGNOZ_PORT", "HTTP_PORT", "GRPC_PORT"]:
            self.env[key] = "0"

    def compose(self, *args, capture=False):
        return subprocess.run([*self.command, *args], cwd=ROOT, env=self.env, timeout=660, check=True,
                              text=True, stdout=subprocess.PIPE if capture else None).stdout

    def port(self, service, port):
        address = self.compose("port", service, str(port), capture=True).strip()
        return int(address.rsplit(":", 1)[1])

    def up(self):
        self.compose("up", "-d")
        self.api = Api(self.port("signoz", 8080))
        self.http = f"http://127.0.0.1:{self.port('collector', 4318)}"
        self.grpc = f"http://127.0.0.1:{self.port('collector', 4317)}"
        wait_for("SigNoz 启动超时", lambda: self.api.request("/api/v1/health") is not None, 300)
        wait_for("OTLP 启动超时", lambda: request(self.http + "/v1/logs", {}) is not None)

    def send(self, signal, payload):
        result = request(self.http + "/v1/" + signal, payload)
        rejected = result.get("partialSuccess", {})
        if any(int(value) for key, value in rejected.items() if key.startswith("rejected")):
            raise RuntimeError("OTLP 拒收部分样本")

    def restart(self):
        self.compose("down")
        self.up()


@contextmanager
def isolated_stack():
    with tempfile.TemporaryDirectory(prefix=".local-", dir=ROOT) as tmp:
        directory = Path(tmp) / "files"
        subprocess.run(["sh", "prepare.sh", str(directory)], cwd=ROOT, check=True, timeout=420)
        stack = Stack(directory)
        try:
            stack.up()
            yield stack
        finally:
            stack.compose("down", "-v")
