# 部署完整监测中心

[方案入口](requirements.md) · [现有监测设计](../../framework/observability/design.md) · [接入与验证说明](../../framework/observability/deployment.md)

Cloud Dev 首期同时启用日志、指标、分布式追踪、主机监测、面板和告警。A 机运行完整监测中心、业务数据库、Redis 和 Nacos。B 机运行各业务进程的采集代理。两机均采集主机指标，按节点分开告警。原有验收记录无法证明该组合在 8 GB 内存和 60 GB 系统盘上有足够余量。

## 部署与隔离

1. 以[平台定义](../../../aspnet-core/observability/platform.yaml)和[受保护入口](../../../aspnet-core/observability/ingestion.yaml)为基线，单独生成 Cloud Dev 配置。保留独立 PostgreSQL 16、Keeper、ClickHouse、迁移任务、SigNoz Core、HAProxy 和单 Collector。版本与镜像摘要随发布记录锁定。首次运行等依赖健康且迁移退出成功，再初始化工作区、管理员、面板和告警。
2. 监测存储网独立。管理 UI 只在回环开放，HAProxy 仅接收私网 OTLP 并透传到 Collector。每服务独立客户端证书。按[现有接入方式](../../../aspnet-core/observability/ingestion.md)在应用网络命名空间内使用回环代理转 mTLS，重建宿主同步重建代理。不得复用匿名开发端口。
3. [当前过滤规则](../../../aspnet-core/observability/secure.yaml)只接受 Production。为 Cloud Dev 单独生成与宿主一致的环境白名单，建议六个宿主均使用 CloudDev 环境名，禁止放宽原规则。ASP.NET 仍启用安全的非 Testing、非 Development 运行配置。验证真实接收数据中的环境值，再按环境和服务查询。HTTP 成功响应本身不能证明遥测已落库。
4. 保留仓库已验证的开发测试用途边界。[监测 README](../../../aspnet-core/observability/README.md)记录了 SigNoz v0.128.0 官方镜像与 PostgreSQL 的授权疑点。扩大使用范围前复核发行物和授权。

## 补齐服务接入

| 对象 | 实施与验收 |
| --- | --- |
| AuthServer、两个网关、两个 API | 复用 Nexus.AspNetCore 注册，分别配置 nexus-auth-server、nexus-iam-gateway、nexus-file-gateway、nexus-iam-api、nexus-file-api。请求可按服务、版本、实例和关联 ID 回查 |
| File Worker | [当前启动入口](../../../aspnet-core/services/src/Nexus.File.Worker/Program.cs)已按[独立宿主说明](../../../aspnet-core/framework/src/Nexus.Observability/README.md)在 Nacos 后、任务装配前注册导出。仍需验证平台可查真实任务耗时、失败和最后成功时间 |
| 主机与平台 | 单独采集 CPU、内存、磁盘、网络、采集队列和最近成功时间。扩展受控指标白名单并做隔离测试。避免授予采集器可写 Docker socket |

跨服务追踪按[网关契约](../../../aspnet-core/gateways/src/Nexus.WebGateway/README.md)登记客户端证书和接收端指纹。网关到 API、各服务到 Issuer 的可信调用走后端直接 TLS 或四层透传，内部 DNS 保留外部名称及证书验证。不得通过未经验证的代理头建立父子关系。异步任务用稳定业务标识关联，验证实际链路，不能编造缺失的 Span。

## 数据量和告警

云开发环境初始全量追踪，指标 15 天、日志 7 天、追踪 3 天。IAM 审计独立保留 90 天。[现有初始化工具](../../../aspnet-core/observability/signoz.py)写入 90、14、7 天，须新增环境参数并读回验证，原环境默认保持不变。缩短有效保留期前确认不可逆删除影响。

- 业务面板覆盖请求量、错误、P95、P99、依赖拓扑、PostgreSQL、Redis、运行时和 Worker。平台面板展示主机资源、磁盘日增、导出错误和队列。仅允许登记的日志模板和字段。使用哨兵值验证没有密码、Cookie、SQL 原文或文件内容。
- 先按 CPU 超过 85% 持续 5 分钟、磁盘超过 80%、服务持续不可用、续签任务失败触发告警。短期证书按剩余有效期比例告警。每日检查证书，短期证书另加高频检查。
- Actions 报告部署、回退与专项失败。邮件使用已有邮箱的认证通道，设置去重和恢复通知。用独立定时探测补足整机离线时无法自报的缺口。测试通知发往隔离接收器。
- Collector 故障时保留有界队列、本地轮转日志和标准错误诊断。验证业务继续成功、恢复后新请求可查，丢失数据不承诺补发。监测自身升级失败单独回退，禁止连带回滚业务库。
