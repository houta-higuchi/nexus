"""Role-scoped Nacos startup documents and loopback HTTPS client API."""
import base64
import json
import time
import urllib.error
import urllib.parse
import urllib.request

from cloud_data import CERTS, CONFIG, ROOT, compose, password, tls
from cloud_host import fixed, require

APPS = ("iam-api", "file-api", "file-worker", "auth-server", "iam-gateway", "file-gateway")


def api(path: str, fields: dict[str, str], token: str = "", read: bool = False) -> dict:
    url = "http://127.0.0.1:8848/nacos/v3/" + path
    params = urllib.parse.urlencode(fields)
    req = urllib.request.Request(url + ("?" + params if read else ""), None if read else params.encode())
    if token:
        req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req, timeout=8) as res:
            return json.load(res)
    except urllib.error.HTTPError as e:
        return {"code": e.code}


def login(name: str, secret: str) -> str:
    value = api("auth/user/login", {"username": name, "password": secret})
    return value.get("accessToken", "")


def nacos(images: dict[str, str]) -> dict[str, str]:
    print("stage=nacos", flush=True)
    tls("config", "DNS:config.nexus.internal", 0)
    nginx = b"""events {}
http {
    access_log off;
    server {
        listen 443 ssl;
        ssl_certificate /run/server.crt;
        ssl_certificate_key /run/server.key;
        location = /nacos/v3/auth/user/login {
            limit_except POST { deny all; }
            proxy_pass http://nacos:8848;
        }
        location = /nacos/v3/client/cs/config {
            limit_except GET { deny all; }
            proxy_pass http://nacos:8848;
        }
        location / { return 403; }
    }
}
"""
    fixed(CONFIG / "config-nginx.conf", nginx)
    env = dict(MODE="standalone", FUNCTION_MODE="config", NACOS_DEPLOYMENT_TYPE="server",
               JVM_XMS="256m", JVM_XMX="512m", JVM_XMN="128m", NACOS_AUTH_ENABLE="true",
               JAVA_OPT_EXT="-XX:TieredStopAtLevel=1 -XX:ActiveProcessorCount=2 -Ddb.pool.config.connection-timeout=300000",
               NACOS_AUTH_TOKEN=base64.b64encode(password("nacos-token").encode()).decode(),
               NACOS_AUTH_IDENTITY_KEY=password("nacos-id"), NACOS_AUTH_IDENTITY_VALUE=password("nacos-value"))
    services = {
        "nacos": dict(image=images["nacos-server"], environment=env, restart="unless-stopped",
                      volumes=[f"{ROOT}/data/derby:/home/nacos/data"], ports=["127.0.0.1:8848:8848"]),
        "config": dict(image=images["nginx"], depends_on=["nacos"], restart="unless-stopped",
                       ports=["127.0.0.1:14443:443"], volumes=[
                           f"{CONFIG}/config-nginx.conf:/etc/nginx/nginx.conf:ro",
                           f"{CERTS}/config.key:/run/server.key:ro", f"{CERTS}/config.crt:/run/server.crt:ro"])}
    path = CONFIG / "configuration.json"
    require(path.exists() or not (ROOT / "data/derby").exists())
    fixed(path, json.dumps({"services": services}).encode())
    compose(path, "up", "-d", "--pull", "never")
    print("stage=readiness", flush=True)
    for _ in range(120):
        try:
            with urllib.request.urlopen("http://127.0.0.1:8848/nacos/v3/admin/core/state/readiness", timeout=4):
                break
        except OSError:
            time.sleep(2)
    else:
        raise ValueError("readiness")
    return configure_readers()


def configure_readers() -> dict[str, str]:
    print("stage=namespace", flush=True)
    admin = password("nacos-admin")
    token = login("nacos", admin)
    if not token:
        api("auth/user/admin", {"password": admin})
        token = login("nacos", admin)
    require(bool(token))
    namespace = {"namespaceId": "cloud-dev"}
    marker = ROOT / "state/nacos-namespace"
    if not marker.exists():
        result = api("admin/core/namespace", {**namespace, "namespaceName": "Nexus Cloud Dev"}, token)
        require(result.get("code") == 0)
        fixed(marker, b"cloud-dev")
    users = {}
    for app in APPS:
        print("stage=" + app, flush=True)
        name, role = "read-" + app, "config-" + app
        passwd = password("nacos-" + app)
        users[app] = passwd
        target = dict(namespace, groupName="NEXUS", dataId=app + ".json")
        doc = json.dumps({"CloudDev": {"Service": app}}, separators=(",", ":"))
        if not (ROOT / ("state/nacos-" + app)).exists():
            if not login(name, passwd):
                require(api("auth/user", dict(username=name, password=passwd), token).get("code") == 0)
            api("auth/role", dict(username=name, role=role), token)
            api("auth/permission", dict(role=role, resource=f"cloud-dev:NEXUS:config/{app}[.]json", action="r"), token)
            existing = api("client/cs/config", target, token, True)
            if existing.get("code") != 0:
                require(existing.get("code") in (404, 20004))
                require(api("admin/cs/config", dict(target, type="json", content=doc), token).get("code") == 0)
        for _ in range(15):
            user = login(name, passwd)
            result = api("client/cs/config", target, user, True)
            if result.get("code") == 0:
                break
            time.sleep(2)
        require(bool(user) and result.get("code") == 0)
        content = result["data"]
        require((content["content"] if isinstance(content, dict) else content) == doc)
        other = "file-api" if app == "iam-api" else "iam-api"
        require(api("client/cs/config", dict(target, dataId=other + ".json"), user, True).get("code") != 0)
        fixed(ROOT / ("state/nacos-" + app), doc.encode())
    return users
