# 0018 IAM 与宿主联合兼容性复验

[工单 17](../../../../.scratch/dotnet-framework/issues/17-iam-integration.md) · [兼容基线](../../../../aspnet-core/docs/framework/baseline.md) · [设计 Q7、14、23、33、35、75–76](../../../../.scratch/dotnet-framework/design.md)

## 背景与基线

以结构收口 b067117 和 main ac45f34 为起点。建树版本 e5dde5a 已含 13 e5dde5a、14 f9c0de6、15 ea059b0、16 0ad5535。此前网关到 IAM 的拒绝审计测试用测试路由签发票据。联合验收需要覆盖实际登录回调和两站点隔离，并通过响应关联 ID 查询唯一的拒绝事件，检查两端追踪。

## 变更内容与范围

扩展 IAM 集成测试，在真实 AuthServer、WebGateway、IAM API 和 DbMigrator 上对照工单 01 的路由、权限、审计、协议、迁移和部署基线。核对框架依赖和宿主装配，发布四个宿主，更新现行文档与测试入口。

## 影响分析

仅使用既有项目、NuGet 包、ABP 模块及隔离的 PostgreSQL 和 Redis 容器。测试覆盖默认配置与显式启用网关双向 TLS 的链路。

不涉及范围包括新增业务、调整已发布契约、迁移或站点部署。真实浏览器与独立发布进程启动由工单 19 验收。

## 实施结果

- [网关关联测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/CorrelationTests.cs) 删除测试专用签票入口。现从登录挑战开始，复用统一会话并通过 OIDC 回调领取 Redis 票据。经双向 TLS 转发后，网关和 IAM 的日志共享 TraceId，各自有不同 SpanId。响应 ID 精确定位唯一拒绝事件，外部指定的 ID 查询不到记录。核对日志排除令牌、票据和原始查询。
- [双站点 HTTP 测试](../../../../aspnet-core/modules/iam/test/Nexus.Iam.IntegrationTests/Gateway/SiteSessionTests.cs) 用一次认证分别完成两个站点的回调。本站票据可用，交换票据值并改成本地 Cookie 名后均返回 401，File 不转发 IAM 路由。
- [逐项对照结果](../../../../aspnet-core/docs/framework/baseline.md#框架接入后的差异) 表明原有 23 个管理操作的路由和输入输出保留，历史迁移与快照完全一致。无残留旧装配或失效启动脚本。本单只改测试及文档。可单独回退实施提交，保留前置各项生产接入。
- 四宿主 Release 发布成功。架构测试 122 项、IAM 领域、应用与持久化测试合计 38 项通过。联合专项 39 通过、0 失败、1 浏览器用例按默认配置跳过。两项负对照均按预期失败。详见[工单验证记录](../../../../.scratch/dotnet-framework/issues/17-iam-integration.md#comments)。
- 实施提交 4c2a41e，同步独立示例后为 5cfd713。合并后解决方案 44 项目构建通过，架构检查新增正反例后 127 项通过。生产装配与 IAM 验收入口未受示例影响。
