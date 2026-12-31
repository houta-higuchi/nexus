"""A08：检查实际生产组合，在独立项目中验证 mTLS、双采集和缩容。"""
from contextlib import contextmanager
from http.client import HTTPSConnection
import json
import os
from pathlib import Path
import re
import secrets
import socket
import ssl
import subprocess
import tempfile
import time
import unittest

from signoz import ROOT, Stack, isolated_stack, wait_for


class Ingestion(unittest.TestCase):
    def test_exposure(self):
        env = dict(os.environ, SIGNOZ_FILES=str(ROOT), INGEST_TLS=str(ROOT),
                   SIGNOZ_DB_PASSWORD=secrets.token_hex(), SIGNOZ_DB_ROOT_PASSWORD=secrets.token_hex(),
                   SIGNOZ_JWT_SECRET=secrets.token_hex(), SIGNOZ_PORT="8080",
                   INGEST_BIND="127.0.0.1", GRPC_PORT="4317", HTTP_PORT="4318")
        command = ["docker", "compose", "-f", "platform.yaml", "-f", "ingestion.yaml"]
        config = json.loads(subprocess.check_output(command + ["config", "--format", "json"], cwd=ROOT, env=env))
        ports = []
        for name, service in config["services"].items():
            self.assertNotIn("network_mode", service)
            for port in service.get("ports", []):
                ports.append((name, port["target"], port["host_ip"]))
        self.assertCountEqual(ports, [("signoz", 8080, "127.0.0.1"), ("edge", 4317, "127.0.0.1"),
                                      ("edge", 4318, "127.0.0.1")])
        core = config["services"]["signoz"]["environment"]
        self.assertTrue(env["SIGNOZ_DB_PASSWORD"] in core["SIGNOZ_SQLSTORE_POSTGRES_DSN"])
        self.assertTrue(env["SIGNOZ_JWT_SECRET"] == core["SIGNOZ_TOKENIZER_JWT_SECRET"])
        collector = config["services"]["secure-collector"]
        self.assertTrue(any(v["source"] == str(ROOT) and v["target"] == "/etc/tls" and v["read_only"]
                            for v in collector["volumes"]))
        del env["INGEST_TLS"]
        self.assertNotEqual(subprocess.run(command + ["config", "--quiet"], env=env, cwd=ROOT,
                                           stderr=subprocess.PIPE).returncode, 0)

    def test_client_loopback(self):
        client = (ROOT / "client.cfg").read_text()
        binds = re.findall(r"^\s*bind\s+(.+)$", client, re.M)
        self.assertCountEqual(binds, ["127.0.0.1:14318", "127.0.0.1:14317"])
        self.assertNotIn("verify none", client)
        self.assertIn("verify required", client)
        self.assertIn("verifyhost", client)

    def test_secure_ingestion(self):
        with isolated_stack() as platform:
            account = (f"{secrets.token_hex(8)}@nexus.test", secrets.token_hex(16) + "Aa8!")
            platform.api.register(*account)
            self.exercise(platform, platform.api.login(*account))

    def exercise(self, platform, admin):
        with ingress(platform) as (stack, tls):
            port = stack.port("edge", 4318)

            def ready():
                try:
                    return write(port, tls, "prod", "logs", {})
                except ssl.SSLEOFError:
                    return False

            wait_for("TLS 入口未就绪", ready)
            for identity in (None, "invalid", "test"):
                with self.assertRaises(ssl.SSLError, msg=identity):
                    write(port, tls, identity, "logs", {})
            grpc_port = stack.port("edge", 4317)
            for identity in (None, "invalid", "test", "prod"):
                context = client_tls(tls, identity)
                # TLS 1.2 在握手完成前校验客户端证书，便于单独验证 gRPC 的认证边界。
                context.maximum_version = ssl.TLSVersion.TLSv1_2
                context.set_alpn_protocols(["h2"])
                with socket.create_connection(("127.0.0.1", grpc_port), timeout=10) as sock:
                    if identity == "prod":
                        with context.wrap_socket(sock, server_hostname="127.0.0.1") as channel:
                            self.assertEqual(channel.selected_alpn_protocol(), "h2")
                    else:
                        with self.assertRaises(ssl.SSLError, msg=identity):
                            context.wrap_socket(sock, server_hostname="127.0.0.1")
            print("mTLS 验证通过", flush=True)

            for replicas, samples in ((2, 8), (1, 2)):
                stack.compose("up", "-d", "--no-recreate", "--scale", f"secure-collector={replicas}")
                nodes = stack.compose("ps", "-q", "secure-collector", capture=True).split()
                self.assertEqual(len(nodes), replicas)
                self.assertEqual(port, stack.port("edge", 4318))
                wait_for("等待统一入口发现健康实例", lambda: healthy(stack) == replicas)
                self.verify(stack, admin, port, tls, samples, {node[:12] for node in nodes})

    def verify(self, stack, admin, port, tls, count, nodes):
        service = "nexus-ingress-" + secrets.token_hex(5)
        stack_frames = "Nexus.Iam.Host.RunAsync\nSystem.Net.Http.<<SendAsync>g__Core|83_0>d.MoveNext"
        expected = [secrets.token_hex(16) for _ in range(count)]
        end = int(time.time() * 1000)
        start = end - 90000
        print(service, start, end, nodes, flush=True)
        for index, trace in enumerate(expected):
            stamp = (end - 30000 - index) * 1000000
            for kind, record, item in batch(trace, stamp):
                if kind == "Logs" and index == 0:
                    item["attributes"] = [a for a in item["attributes"] if a["key"] != "SafeStack"]
                    item["attributes"].append(attribute("SafeStack", stack_frames))
                resources = []
                for env in ("Production", "Testing"):
                    resource = {"attributes": [attribute("service.name", service),
                                               attribute("service.instance.id", str(index)),
                                               attribute("deployment.environment.name", env),
                                               attribute("custom", "sentinel-resource")]}
                    sample = item
                    if env == "Testing" and kind != "Metrics":
                        sample = dict(item, traceId=secrets.token_hex(16))
                    records = [sample]
                    if kind == "Logs":
                        records.append(dict(sample, body={"stringValue": "sentinel-body"}))
                    else:
                        records.append(dict(sample, name="sentinel-name"))
                    scope = {"name": "sentinel-scope", "version": "sentinel-version"}
                    resources.append({"resource": resource, "schemaUrl": "https://sentinel-resource.invalid",
                                      "scope" + kind: [{"scope": scope, "schemaUrl": "https://sentinel-scope.invalid",
                                                       record: records}]})
                signal = "traces" if kind == "Spans" else kind.lower()
                payload = {"resource" + kind: resources}
                if index == 0 and signal == "logs":
                    stack.compose("exec", "-T", "sender", "wget", "-qO-", "--header=Content-Type: application/json",
                                  "--post-data=" + json.dumps(payload), "http://127.0.0.1:14318/v1/logs", capture=True)
                else:
                    write(port, tls, "prod", signal, payload)

        def query(signal):
            # 空工作区尚无 service.name 字段。先用内置字段等到本轮信号可查。
            first = admin.query(start, {"signal": signal, "limit": 1,
                                        "filter": {"expression": f"trace_id = '{expected[0]}'"}}, end)
            if not first.get("rows"):
                return None
            result = admin.query(start, {"signal": signal, "limit": 100,
                                         "filter": {"expression": f"service.name = '{service}'"}}, end)
            rows = [r["data"] for r in result.get("rows") or []]
            return rows if len(rows) >= count else None

        for signal in ("logs", "traces"):
            rows = poll(signal, lambda: query(signal))
            self.assertCountEqual([row["trace_id"] for row in rows], expected)
            self.assertNotIn("sentinel-", json.dumps(rows))
            if signal == "logs":
                self.assertEqual([row["trace_id"] for row in rows
                                  if (row.get("attributes_string") or {}).get("SafeStack") == stack_frames], [expected[0]])
                self.assertEqual({row["resources_string"]["nexus.collector.id"] for row in rows}, nodes)
            print(signal, len(rows), flush=True)

        raw = admin.scalar(f"""
            SELECT trace_id, name, attributes_string, events, status_message
            FROM signoz_traces.distributed_signoz_index_v3
            WHERE resources_string['service.name'] = '{service}'
              AND timestamp >= fromUnixTimestamp64Milli($start_timestamp_ms)
              AND timestamp < fromUnixTimestamp64Milli($end_timestamp_ms)""", start, end)
        self.assertCountEqual([row[0] for row in raw], expected)
        self.assertNotIn("sentinel-", json.dumps(raw))

        def ready():
            points = counter(admin, start, end, service)
            return points if len(points) >= count else None

        points = poll("计数", ready)
        self.assertNotIn("sentinel-", json.dumps(points))
        self.assertCountEqual([(json.loads(labels)["service.instance.id"], value) for labels, value in points],
                              [(str(i), 1) for i in range(count)])
        self.assertTrue(all(json.loads(labels)["deployment.environment.name"] == "Production"
                            for labels, _ in points))
        print("计数", sum(value for _, value in points), flush=True)


def poll(description, check):
    def read():
        try:
            return check()
        except socket.timeout:  # Python 3.9 的 socket.timeout 不继承 TimeoutError
            return None
    return wait_for(description, read, 180)


def healthy(stack):
    csv = stack.compose("exec", "-T", "edge", "wget", "-qO-", "http://127.0.0.1:8404/status;csv", capture=True)
    return sum(line.startswith("http,node") and ",UP," in line for line in csv.splitlines())


def counter(admin, start, end, service):
    # 直接按实例核对 Delta 样本，避免重采样或按时间点去重掩盖物理重行。
    if not re.fullmatch("nexus-ingress-[a-f0-9]+", service):
        raise ValueError(service)
    sql = f"""
        SELECT series.labels_raw, value
        FROM signoz_metrics.distributed_samples_v4
        GLOBAL INNER JOIN (
            SELECT fingerprint, any(labels) AS labels_raw
            FROM signoz_metrics.distributed_time_series_v4
            WHERE metric_name IN ('nexus.ingestion.probe', 'sentinel-name')
              AND JSONExtractString(labels, 'service.name') = '{service}'
            GROUP BY fingerprint
        ) AS series USING fingerprint
        WHERE metric_name IN ('nexus.ingestion.probe', 'sentinel-name')
          AND unix_milli >= $start_timestamp_ms AND unix_milli < $end_timestamp_ms"""
    return admin.scalar(sql, start, end)


def attribute(key, value):
    return {"key": key, "value": {"stringValue": value}}


def batch(trace, stamp):
    item = {"traceId": trace, "spanId": secrets.token_hex(8), "attributes": [attribute("token", "sentinel-token"),
            attribute("nexus.ai.outcome", "sentinel-outcome"),
            attribute("db.query.text", "SELECT 'sentinel-raw-sql'"),
            attribute("http.route", "/users/sentinel-route"),
            attribute("SafeStack", "Exception: sentinel-message")]}
    yield "Logs", "logRecords", dict(item, timeUnixNano=str(stamp), severityNumber=9,
                                     body={"stringValue": "Redis connection established"})
    yield "Spans", "spans", dict(item, name="http.server", kind=2,
                                 status={"code": 2, "message": "sentinel-error"},
                                 events=[{"name": "sentinel-event", "timeUnixNano": str(stamp)}],
                                 startTimeUnixNano=str(stamp - 1000000), endTimeUnixNano=str(stamp))
    point = {"timeUnixNano": str(stamp), "startTimeUnixNano": str(stamp - 1000000), "asInt": "1",
             "attributes": [attribute("token", "sentinel-token"),
            attribute("nexus.ai.outcome", "sentinel-outcome"),
            attribute("db.query.text", "SELECT 'sentinel-raw-sql'"),
            attribute("http.route", "/users/sentinel-route"),
            attribute("SafeStack", "Exception: sentinel-message")]}
    yield "Metrics", "metrics", {"name": "nexus.ingestion.probe", "unit": "1",
                                  "sum": {"aggregationTemporality": 1, "isMonotonic": True, "dataPoints": [point]}}


def certificates(directory):
    def openssl(*args):
        subprocess.run(["openssl", *args], cwd=directory, check=True, stderr=subprocess.PIPE)

    server = directory / "server"
    server.mkdir()
    for identity in ("prod", "test"):
        openssl("req", "-new", "-x509", "-nodes", "-newkey", "rsa:2048", "-days", "1",
                "-subj", f"/CN={identity}-authority", "-addext", "basicConstraints=critical,CA:TRUE",
                "-keyout", identity + "-ca.key", "-out", identity + "-ca.pem")
    for identity in ("prod", "test", "invalid", "server"):
        name = "server/server" if identity == "server" else identity
        issuer = "test" if identity == "test" else "prod"
        usage = "serverAuth\nsubjectAltName=IP:127.0.0.1,DNS:edge" if identity in ("invalid", "server") else "clientAuth"
        (directory / "usage").write_text("extendedKeyUsage=" + usage + "\n")
        openssl("req", "-new", "-nodes", "-newkey", "rsa:2048", "-subj", f"/CN={identity}",
                "-keyout", name + ".key", "-out", "request")
        openssl("x509", "-req", "-in", "request", "-days", "1", "-CA", issuer + "-ca.pem",
                "-CAkey", issuer + "-ca.key", "-CAcreateserial", "-extfile", "usage", "-out", name + ".pem")
    (server / "clients.pem").write_bytes((directory / "prod-ca.pem").read_bytes())
    client = directory / "client"
    client.mkdir()
    (client / "servers.pem").write_bytes((directory / "prod-ca.pem").read_bytes())
    pem = client / "client.pem"
    pem.write_bytes((directory / "prod.pem").read_bytes() + (directory / "prod.key").read_bytes())
    pem.chmod(0o600)


@contextmanager
def ingress(platform):
    with tempfile.TemporaryDirectory(dir=ROOT, prefix=".local-") as tmp:
        directory = Path(tmp)
        certificates(directory)
        files = directory / "files"
        subprocess.run(["sh", "prepare.sh", str(files)], cwd=ROOT, check=True)
        stack = Stack(files)
        override = directory / "test.yaml"
        config = {"networks": {"default": {"external": True, "name": platform.command[3] + "_default"}}}
        owner = f"{os.getuid()}:{os.getgid()}"
        config["services"] = {"secure-collector": {"user": owner}, "sender": {
            "image": "haproxy:3.2-alpine@sha256:b0277d2d1dd31051fc74fe5f81b3ed1c9df10046b43a5ec3cf7eb3ce1e7a7d62",
            "depends_on": ["edge"],
            "user": owner,
            "environment": {"OTLP_HOST": "edge"},
            "volumes": ["./client.cfg:/usr/local/etc/haproxy/haproxy.cfg:ro",
                        f"{directory}/client:/etc/tls:ro"]}}
        if os.getenv("SIGNOZ_MOUNT_COLLECTOR") == "1":
            config["services"]["secure-collector"].update({
                "image": "clickhouse/clickhouse-server:25.5.6",
                "volumes": [f"{files}/signoz-otel-collector:/signoz-otel-collector:ro"]})
        override.write_text(json.dumps(config))
        stack.command = stack.command[:4] + ["-f", "ingestion.yaml", "-f", str(override)]
        stack.env.update(INGEST_TLS=str(directory / "server"), INGEST_BIND="127.0.0.1")
        print("隔离入口项目", stack.command[3], flush=True)
        try:
            stack.compose("up", "-d")
            yield stack, directory
        finally:
            stack.compose("down")


def client_tls(directory, identity):
    context = ssl.create_default_context(cafile=str(directory / "prod-ca.pem"))
    if identity:
        context.load_cert_chain(directory / (identity + ".pem"), directory / (identity + ".key"))
    return context


def write(port, directory, identity, signal, payload):
    context = client_tls(directory, identity)
    client = HTTPSConnection("127.0.0.1", port, timeout=10, context=context)
    try:
        client.request("POST", f"/v1/{signal}", json.dumps(payload), {"Content-Type": "application/json"})
        response = client.getresponse()
        if response.status != 200 or any(json.loads(response.read() or b"{}").get("partialSuccess", {}).values()):
            raise RuntimeError(f"{signal}: HTTP {response.status} 或部分拒收")
        return True
    finally:
        client.close()
