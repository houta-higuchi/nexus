# 0002 Framework 配置中心接入实施

## 变更背景

[规格编制记录](0001-spec.md)仅发布了规格。本次根据用户实施[配置中心接入规格](../../../../.scratch/framework-configuration-center/spec.md)的指令，采用其中首版建议，面向 IAM API 验证启动配置与既有审计清理行为。本记录不代替独立人工评审，也不表示已有额外的评审结论。

## 变更内容

- Framework 封装 Nacos 3.x Client OpenAPI 的登录和单文档读取。IAM API 在首次消费配置和 ABP 装配前异步加载一次，保留 `IamHost.CreateAsync` 显式注入。默认关闭，启用时完整验证后按键合并，失败终止启动。
- 本地 `Nacos` 节使用 `Enabled`、`ServerUrl`（含 `/nacos` 上下文）、`NamespaceId`、`Group`、`DataId`、`Username`、`Password` 和 `TimeoutSeconds`（默认共用 10 秒）。使用 HTTPS，仅回环测试允许 HTTP。令牌仅进请求头。配置按显式测试覆盖、命令行、环境变量、远程、本地文件、默认值递减。
- 在隔离环境验证启动、真实鉴权、审计清理、依赖与浏览器边界。补充部署、验证和回退说明。

## 变更范围

本次为 Framework 单项功能变更，按共同配置约定并行实施，合入后复验全部验收条件。

| 工单 | 范围 | 规格验收 |
| --- | --- | --- |
| [01 启动接入](../../../../.scratch/framework-configuration-center/issues/01-startup.md) | .NET 解决方案、Framework 项目、IAM API 宿主、受控端点测试及项目说明 | A2、A4、A5、A6 |
| [02 真实服务集成](../../../../.scratch/framework-configuration-center/issues/02-integration.md) | IAM 集成测试、容器装配、测试说明 | A1、A3、A6 |
| [03 边界与部署](../../../../.scratch/framework-configuration-center/issues/03-boundaries.md) | 架构检查、浏览器产物检查、部署文档与验证脚本 | A7、A8 |

## 不涉及范围

不改变审计规则、数据库、业务模块、公开 API、前端运行逻辑或其他宿主。不提供配置转发、发布、热更新、离线缓存、服务发现、多文档或多平台适配。不迁移既有凭据，不部署生产集群，不实现其他语言客户端，不改写 ADR。

## 影响分析

IAM API 宿主新增对独立技术项目 `Nexus.Configuration.Nacos` 的直接依赖，Framework 不引用 IAM。启用后启动依赖远程服务可用性，运行时读取不依赖网络。保留期缩短会导致过期审计被删除，回退配置无法恢复已删除的数据。部署须隔离只读身份与发布身份，保护凭据、日志和浏览器产物。真实服务测试通过 Testcontainers 额外依赖固定版本的 Nacos 镜像和 Docker，隔离于生产环境。

## 最终实施结果

待实施与验证。合入后回填实际镜像版本、变更差异及原因、A1 至 A8 和[后端回归](../../../../aspnet-core/docs/testing.md)结果。必要环境缺失时记录 `BLOCKED` 及原因。
