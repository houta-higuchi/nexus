Status: ready-for-agent
Blocked by: None

# 01 SigNoz 社区版独立部署

## 交付内容

运维人员在隔离内网独立启动固定版本的 SigNoz 社区版及其 Collector、ClickHouse 和独立 PostgreSQL 元数据库。提供无密钥部署示例以及其他工单可复用的隔离启动、发送和限时回查入口。

[规格](../spec.md)用户故事 29、30、31、32。对应[验收标准](../../../docs/framework/observability/acceptance.md) A01、A08、A09。

## 验收条件

- [ ] Build Verification　独立 Compose 定义可解析，镜像版本固定，元数据库和账号与 IAM 隔离，默认本机入口无须依赖业务宿主或云服务。
- [ ] Integration Test　首次启动后拒绝匿名查询。两个独立管理员能同时登录同一工作区，分别查询全部合成服务并管理面板和告警。
- [ ] Integration Test　发送有唯一测试标识的 OTLP 日志、指标和追踪，在超时前通过平台查询接口分别读回，验证值及服务身份。
- [ ] Integration Test　重启容器并保留持久卷，两个账号、测试面板及规则仍在。回查指标、日志、追踪的保留期分别为 90、14、7 天。

## Comments
