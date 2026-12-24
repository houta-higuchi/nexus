# 0006 更正 A08 和联合技术验收结论

## 变更背景与依据

2026-12-24，基线 `68216b7`。[复核记录 0005](0005-review.md) 将自托管社区版解释为必须从 `cmd/community` 构建，并在工单 01 的登录验收条件中增加了这一要求。[原始规格](../../../../.scratch/framework-observability/spec.md) 要求真实自托管社区版、独立 PostgreSQL 元数据库和多人管理，不依赖商业版功能。原工单未限定源码构建入口。

SigNoz 的 [Docker 指南](https://signoz.io/docs/install/docker/)和 [Linux 指南](https://signoz.io/docs/install/linux/)均将未配置许可证的自托管方式列为 Self-Hosted Community。前者的容器示例包含 PostgreSQL 16，后者也列出 PostgreSQL。以此核对部署模式，固定版本的行为以实际测试为准。

## 变更内容与范围

恢复[工单 01](../../../../.scratch/framework-observability/issues/01-signoz.md)原验收文字，按原条件核对该单和[工单 18](../../../../.scratch/framework-observability/issues/18-acceptance.md)的未勾选项。在两单追加说明，同步更正当前需求、设计、验收、运行指南与部署 README 的结论。

## 不涉及范围

不调整规格、设计约束或测试门槛。不改历史评论、0001～0005、应用代码、部署配置、依赖或测试数据。本次仅核对已有证据，不重新执行运行时测试。

## 影响分析

官方 `signoz/signoz:v0.128.0` 未配置许可证或试用密钥，启动日志仍为 `variant=enterprise`。该版 `cmd/community` 只注册 SQLite，PostgreSQL 实现涉及 `ee`。本次技术结论只适用于已测的无许可证自托管开发测试环境。生产使用前仍须向 SigNoz 核实该发行物和 PostgreSQL 实现的[授权边界](../../../../aspnet-core/observability/README.md#版本与授权边界)。本次不作生产授权结论。

## 最终实施结果

- **A08 通过。** [工单 01](../../../../.scratch/framework-observability/issues/01-signoz.md)及[平台最终复验](0005-review.md#平台最终复验)记录了独立 PostgreSQL 16、匿名查询被拒、两个管理员同时登录、查询两个服务的三信号及各自管理面板和规则。保留卷重建后账号和配置仍在，指标、日志和追踪保留期分别为 90、14 和 7 天。[工单 03](../../../../.scratch/framework-observability/issues/03-ingestion.md)及复验覆盖未授权写入被拒、双 Collector 的 8 组信号无缺失或重复，缩容后 2 组仍可查。
- **联合技术验收通过。** [复核与补跑](0005-review.md)记录了 Release 21 个工程 502/502 通过，含 15 个浏览器用例。独立压测 7,600 个请求均成功。隔离平台分段验证九类视图、Webhook、模拟 Agent 和同一发布物切换与回退。沿用此前披露的挂载官方 Collector 二进制等验证边界。
- **Static Analysis 通过。** 对照主工作树原件，规格一致，18 张工单的验收条件去掉勾选差异后逐字一致，69/69 项已勾选，历史评论保持原文。检查 18 张工单与 6 份相关文档共 192 个相对链接及锚点、功能目录和 `git diff --check`，均通过。
