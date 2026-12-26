"""Shanghai Cloud Dev service contracts. Ports refer only to host bindings."""
from typing import NamedTuple, TypedDict


class Service(NamedTuple):
    role: str
    ready: str
    volumes: tuple[str, ...] = ()
    bind: str = "internal"
    mode: str = "resident"


SERVICES = {
    "postgres": Service("infrastructure", "PostgreSQL 16 双库 TLS 授权读写", ("data/postgres",), "private"),
    "redis": Service("infrastructure", "Redis 7 TLS 授权读写", bind="private"),
    "nacos": Service("infrastructure", "Nacos 3.2.4 鉴权及 Derby 持久化", ("data/derby",), "loopback"),
    "nacos-tls": Service("infrastructure", "HTTPS 身份与快照读取", bind="private"),
    "signoz-postgres": Service("observability", "独立 PostgreSQL 16 可用", ("data/signoz-postgres",)),
    "keeper": Service("observability", "Keeper 可查询", ("data/keeper",)),
    "clickhouse": Service("observability", "ClickHouse ping", ("data/clickhouse",)),
    "signoz-migrate": Service("observability", "监测迁移成功退出", mode="on-demand"),
    "signoz": Service("observability", "可查询已写入的三类信号", bind="loopback"),
    "collector": Service("observability", "mTLS 接收并导出"),
    "haproxy": Service("observability", "OTLP 透传及未授权拒绝", bind="private"),
    "db-migrator": Service("application", "逐库核验迁移历史和种子，成功退出", mode="on-demand"),
    "auth-server": Service("application", "发现文档 issuer 与 SSO 静态版本匹配"),
    "iam-api": Service("application", "授权身份查询成功"),
    "file-api": Service("application", "授权上传下载及摘要校验", ("data/file",)),
    "file-worker": Service("application", "任务完成标记可查", ("data/file",)),
    "iam-gateway": Service("application", "IAM 静态版本、登录回调与退出"),
    "file-gateway": Service("application", "File 静态版本、免登与退出"),
    "nginx": Service("edge", "配置校验及三站 HTTPS 回源", ("certbot",), "loopback"),
}

COMMON = ["ca-certificates", "curl", "gnupg", "docker-engine", "compose-v2", "restic",
          "host-collector", "systemd-timers", "firewall", "time-sync", "logrotate"]


class Node(TypedDict):
    cpu: int
    memoryGB: int
    roles: list[str]
    software: list[str]


NODES: dict[str, Node] = {
    "A": {"cpu": 4, "memoryGB": 8, "roles": ["infrastructure", "observability"],
          "software": COMMON + ["postgresql-client-16", "signoz-assets"]},
    "B": {"cpu": 2, "memoryGB": 4, "roles": ["edge", "application"],
          "software": COMMON + ["certbot"]},
}

# Minimum startup prerequisites. The environment may add ordering constraints.
REQUIRES = {
    "nacos-tls": {"nacos"},
    "clickhouse": {"keeper"},
    "signoz-migrate": {"clickhouse"},
    "signoz": {"signoz-postgres", "signoz-migrate"},
    "collector": {"signoz-migrate"},
    "haproxy": {"collector"},
    "db-migrator": {"postgres"},
    "auth-server": {"db-migrator", "postgres", "nacos-tls"},
    "file-worker": {"db-migrator", "postgres", "nacos-tls"},
    "nginx": {"auth-server", "iam-gateway", "file-gateway"},
}
for site in ("iam", "file"):
    REQUIRES[f"{site}-api"] = {"auth-server", "postgres", "nacos-tls"}
    REQUIRES[f"{site}-gateway"] = {"auth-server", f"{site}-api", "redis", "nacos-tls"}
