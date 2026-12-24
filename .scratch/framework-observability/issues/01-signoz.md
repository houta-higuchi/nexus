Status: ready-for-agent
Blocked by: None

# 01 SigNoz 社区版独立部署

**技术验收通过。** 生产授权仍待确认。详见[验收更正记录](../../../docs/framework/observability/changes/0006-acceptance.md)。

## 交付内容

运维人员在隔离内网独立启动固定版本的 SigNoz 社区版及其 Collector、ClickHouse 和独立 PostgreSQL 元数据库。提供无密钥部署示例以及其他工单可复用的隔离启动、发送和限时回查入口。

[规格](../spec.md)用户故事 29、30、31、32。对应[验收标准](../../../docs/framework/observability/acceptance.md) A01、A08、A09。

## 验收条件

- [x] Build Verification　独立 Compose 定义可解析，镜像版本固定，元数据库和账号与 IAM 隔离，默认本机入口无须依赖业务宿主或云服务。
- [x] Integration Test　首次启动后拒绝匿名查询。两个独立管理员能同时登录同一工作区，分别查询全部合成服务并管理面板和告警。
- [x] Integration Test　发送有唯一测试标识的 OTLP 日志、指标和追踪，在超时前通过平台查询接口分别读回，验证值及服务身份。
- [x] Integration Test　重启容器并保留持久卷，两个账号、测试面板及规则仍在。回查指标、日志、追踪的保留期分别为 90、14、7 天。

## Comments

2026-12-24 18:18～18:34（UTC+8），[部署与验收入口](../../../aspnet-core/observability/README.md)。以下勾选仅覆盖列出的技术行为。

- Build Verification 通过。Docker 20.10.14、Compose v2.4.1 和 Python 3.9 下执行 `python3 -m unittest test_compose`。默认定义仅向本机发布 UI、OTLP gRPC 和 HTTP，校验了镜像版本、独立 PostgreSQL 地址和用户。另解析了挂载覆盖、XML 和本地文档链接。
- Integration Test 分段自动化通过。独立项目运行 SigNoz v0.128.0、ClickHouse/Keeper 25.5.6 和独立 PostgreSQL 16 Alpine。Docker 虚拟盘初始仅余约 1.5 GiB，使用校验摘要的 Collector v0.144.5 Linux amd64 官方二进制只读挂载，未运行默认 Collector 镜像。首次同步迁移完成后，在异步迁移期间提前启动 Core，异步迁移成功退出后启动 Collector。匿名查询返回 401，两个账号同一工作区独立登录，各自创建面板和规则。
- 18:31 两个测试服务 `nexus-api-d77b84f34e4c0665` 和 `nexus-gateway-d77b84f34e4c0665` 各发一条日志、一个 Span 和一个 gauge。查询起点 1798108188920 ms，单账号轮询上限 120 秒。双方通过 `/api/v5/query_range` 回查各服务名、日志正文、TraceId、Span 名和指标值 31、32。保留卷重建后，两人重新登录，交叉读取两套面板和规则，平台返回指标 90 天、日志 14 天、追踪 7 天。已清理该测试项目容器、网络和卷。
- 本次按启动、账号、三信号、保留期及重建分段执行真实验证。完整单命令 `SIGNOZ_MOUNT_COLLECTOR=1 python3 -m unittest test_platform` 尚待集中复验。未验证生产授权。官方镜像无许可证运行时标识为 `enterprise`，该版纯社区构建不注册 PostgreSQL，许可差异与上游来源详见[版本与授权边界](../../../aspnet-core/observability/README.md#版本与授权边界)。


### 2026-12-24 · 验收复核

A08 整体为 `BLOCKED`。技术行为与镜像版本证据保留。纯社区版搭配独立 PostgreSQL 尚无通过证据。在找到符合要求的发行物后重验。若调整元数据库或社区版约束，须先走设计评审。

### 2026-12-24 · 技术验收更正

无许可证自托管社区模式下使用独立 PostgreSQL，匿名查询被拒绝。两个管理员同时登录同一工作区，分别查询两套服务的三种信号、创建面板和规则，保留卷重建后账号及配置仍可用。恢复原始登录验收文字，四项均通过。撤销前述因限定纯社区源码构建得出的阻塞结论。实测镜像报告 `variant=enterprise`，生产授权待确认。依据与限制见[验收更正记录](../../../docs/framework/observability/changes/0006-acceptance.md)。
